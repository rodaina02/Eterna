using Eterna.Infrastructure.Persistence;
using Npgsql;

const string projectRef = "jgokcyoeesthmvqvroqr";
const string host = "aws-0-eu-west-1.pooler.supabase.com";
var password = Environment.GetEnvironmentVariable("ETERNA_STAGE73C_APP_PASSWORD");
if (string.IsNullOrWhiteSpace(password))
{
    Console.Error.WriteLine("Protected runtime password was not supplied.");
    return 2;
}

var ca = @"D:\Eterna\Eterna Files\prod-ca-2021.crt";
if (!File.Exists(ca))
{
    Console.Error.WriteLine("Pinned Supabase CA file is missing.");
    return 2;
}

try
{
    var settings = new NpgsqlConnectionStringBuilder
    {
        Host = host,
        Port = 5432,
        Database = "postgres",
        Username = $"eterna_app.{projectRef}",
        Password = password,
        SslMode = SslMode.VerifyFull,
        RootCertificate = ca,
        Pooling = true,
        MaxPoolSize = 2,
        MinPoolSize = 0,
        Timeout = 10,
        CommandTimeout = 15,
        SearchPath = "public",
        ApplicationName = "eterna-stage73c-npgsql"
    };
    var normalized = DatabaseConnectionValidator.ValidateAndNormalize(settings.ConnectionString, isDevelopment: false);
    await using var source = new NpgsqlDataSourceBuilder(normalized).Build();

    var firstPid = 0;
    await using (var first = await source.OpenConnectionAsync())
    {
        var identity = await Scalar<string>(first, "SELECT current_database() || '|' || current_user || '|' || session_user || '|' || current_setting('server_version') || '|' || current_setting('search_path')");
        if (identity != "postgres|eterna_app|eterna_app|17.12|public")
            throw new InvalidOperationException("Target identity mismatch; no session-state probe performed.");
        var counts = await Scalar<string>(first, "SELECT (SELECT count(*) FROM public.\"Clients\") || '|' || (SELECT count(*) FROM public.\"ContactSubmissions\") || '|' || (SELECT count(*) FROM data_protection.\"DataProtectionKeys\")");
        if (counts != "0|0|0")
            throw new InvalidOperationException("Unexpected application data; no session-state probe performed.");
        firstPid = await Scalar<int>(first, "SELECT pg_backend_pid()");
        Console.WriteLine($"NPGSQL_TARGET_VERIFIED role=eterna_app version=17.12 rows={counts} ssl=VerifyFull pool=2");

        await using (var prepared = new NpgsqlCommand("SELECT count(*) FROM public.\"Clients\"", first))
        {
            await prepared.PrepareAsync();
            var count = Convert.ToInt64(await prepared.ExecuteScalarAsync());
            if (count != 0) throw new InvalidOperationException("Prepared catalog query mismatch.");
        }
        Console.WriteLine("PREPARED_STATEMENT_OK");

        foreach (var statement in new[]
        {
            "CREATE TEMP TABLE stage73c_pool_reset (id integer) ON COMMIT PRESERVE ROWS",
            "INSERT INTO stage73c_pool_reset VALUES (1)",
            "SET search_path TO pg_temp, public"
        })
        {
            await using var temp = new NpgsqlCommand(statement, first);
            await temp.ExecuteNonQueryAsync();
        }
        if (await Scalar<long>(first, "SELECT count(*) FROM stage73c_pool_reset") != 1)
            throw new InvalidOperationException("Temporary relation was not visible in its creating session.");
    }

    await using (var second = await source.OpenConnectionAsync())
    {
        var secondPid = await Scalar<int>(second, "SELECT pg_backend_pid()");
        var path = await Scalar<string>(second, "SELECT current_setting('search_path')");
        var tempCount = await Scalar<long>(second, "SELECT count(*) FROM pg_class WHERE relname='stage73c_pool_reset' AND relnamespace=pg_my_temp_schema()");
        if (path != "public" || tempCount != 0)
            throw new InvalidOperationException("Pooled session state or temporary relation leaked.");
        Console.WriteLine($"POOL_RESET_OK same_backend={firstPid == secondPid} search_path=public temp_relations=0");
        if (firstPid != secondPid)
            Console.WriteLine("POOL_REUSE_INCONCLUSIVE: Supavisor assigned a different backend.");
        else
            Console.WriteLine("POOL_REUSE_VERIFIED");
    }

    for (var i = 0; i < 4; i++)
    {
        await using var connection = await source.OpenConnectionAsync();
        if (await Scalar<string>(connection, "SELECT current_user") != "eterna_app")
            throw new InvalidOperationException("Runtime identity changed on reconnect.");
    }
    Console.WriteLine("BOUNDED_RECONNECTS_OK count=4 max_pool=2");

    var cancellationObserved = false;
    await using (var interrupted = await source.OpenConnectionAsync())
    {
        await using var command = new NpgsqlCommand("SELECT pg_sleep(10)", interrupted);
        using var canceled = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        try { await command.ExecuteNonQueryAsync(canceled.Token); }
        catch (OperationCanceledException) { cancellationObserved = true; }
        catch (PostgresException exception) when (exception.SqlState == "57014") { cancellationObserved = true; }
        catch (NpgsqlException exception) when (exception.InnerException is OperationCanceledException) { cancellationObserved = true; }
    }
    if (!cancellationObserved)
        throw new InvalidOperationException("The bounded read-only command did not observe cancellation.");
    Console.WriteLine("CLIENT_CANCELLATION_OBSERVED");
    await using (var recovered = await source.OpenConnectionAsync())
    {
        if (await Scalar<string>(recovered, "SELECT current_user") != "eterna_app")
            throw new InvalidOperationException("Connection did not recover after client cancellation.");
    }
    Console.WriteLine("CLIENT_RECOVERY_OK");
    return 0;
}
catch (Exception exception)
{
    // Never print exception.Message: Npgsql may include connection details.
    Console.Error.WriteLine($"NPGSQL_PROBE_FAILED type={exception.GetType().Name} sqlstate={(exception as PostgresException)?.SqlState ?? "none"}");
    return 1;
}

static async Task<T> Scalar<T>(NpgsqlConnection connection, string sql)
{
    await using var command = new NpgsqlCommand(sql, connection);
    var value = await command.ExecuteScalarAsync();
    return (T)Convert.ChangeType(value!, typeof(T));
}
