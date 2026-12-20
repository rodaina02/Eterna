using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Eterna.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Eterna.Infrastructure.Tests;

public sealed class DatabaseConnectivityProbeTests
{
    [Fact]
    public async Task AddInfrastructure_registers_NpgsqlDatabaseConnectivityProbe_as_singleton_sharing_NpgsqlDataSource()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.proj;Password=test-secret;SSL Mode=Require;Pooling=true;Maximum Pool Size=5;Minimum Pool Size=0"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration, new FakeHostEnvironment("Production"));

        await using var provider = services.BuildServiceProvider();

        var probe1 = provider.GetRequiredService<IDatabaseConnectivityProbe>();
        var probe2 = provider.GetRequiredService<IDatabaseConnectivityProbe>();
        var sharedDataSource = provider.GetRequiredService<NpgsqlDataSource>();

        Assert.IsType<NpgsqlDatabaseConnectivityProbe>(probe1);
        Assert.Same(probe1, probe2);
        Assert.NotNull(sharedDataSource);
        // Only one NpgsqlDataSource singleton exists in the container (no second connection pool).
        Assert.Single(services, d => d.ServiceType == typeof(NpgsqlDataSource));
    }

    [Fact]
    public async Task CanConnectAsync_executes_select_1_and_disposes_connection_without_disposing_shared_data_source()
    {
        using var dataSource = new FakeDbDataSource();
        var logger = new RecordingLogger<NpgsqlDatabaseConnectivityProbe>();
        var probe = new NpgsqlDatabaseConnectivityProbe(dataSource, TimeSpan.FromSeconds(3), logger);

        var result = await probe.CanConnectAsync();

        Assert.True(result);
        Assert.Equal(1, dataSource.ConnectionsCreated);
        Assert.Equal(1, dataSource.ConnectionsDisposed);
        Assert.Equal(0, dataSource.DisposeCount);
        Assert.Equal("SELECT 1", dataSource.LastCommandText);
        Assert.Equal(3, dataSource.LastCommandTimeout);
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task CanConnectAsync_propagates_caller_cancellation()
    {
        using var dataSource = new FakeDbDataSource
        {
            OnOpenConnectionAsync = async ct => await Task.Delay(Timeout.InfiniteTimeSpan, ct)
        };
        var logger = new RecordingLogger<NpgsqlDatabaseConnectivityProbe>();
        var probe = new NpgsqlDatabaseConnectivityProbe(dataSource, TimeSpan.FromSeconds(5), logger);

        using var callerCts = new CancellationTokenSource();
        await callerCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => probe.CanConnectAsync(callerCts.Token));
        Assert.Equal(0, dataSource.DisposeCount);
    }

    [Fact]
    public async Task CanConnectAsync_returns_false_and_logs_sanitized_warning_on_internal_timeout()
    {
        using var dataSource = new FakeDbDataSource
        {
            OnOpenConnectionAsync = async ct => await Task.Delay(Timeout.InfiniteTimeSpan, ct)
        };
        var logger = new RecordingLogger<NpgsqlDatabaseConnectivityProbe>();
        var probe = new NpgsqlDatabaseConnectivityProbe(dataSource, TimeSpan.FromMilliseconds(50), logger);

        var result = await probe.CanConnectAsync();

        Assert.False(result);
        Assert.Equal(0, dataSource.DisposeCount);
        var message = Assert.Single(logger.Messages);
        Assert.Contains("TaskCanceledException", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CanConnectAsync_returns_false_and_never_logs_connection_string_or_exception_message_on_failure()
    {
        using var dataSource = new FakeDbDataSource
        {
            OnOpenConnectionAsync = _ => throw new InvalidOperationException(
                "Connection failed for Host=secret-db.internal;Password=super-secret-password")
        };
        var logger = new RecordingLogger<NpgsqlDatabaseConnectivityProbe>();
        var probe = new NpgsqlDatabaseConnectivityProbe(dataSource, TimeSpan.FromSeconds(3), logger);

        var result = await probe.CanConnectAsync();

        Assert.False(result);
        Assert.Equal(0, dataSource.DisposeCount);
        var message = Assert.Single(logger.Messages);
        Assert.Contains("InvalidOperationException", message, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret-password", message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-db.internal", message, StringComparison.Ordinal);
    }

    private sealed class FakeDbDataSource : DbDataSource
    {
        private int _connectionsCreated;
        private int _connectionsDisposed;
        private int _disposeCount;

        public Func<CancellationToken, Task>? OnOpenConnectionAsync { get; init; }
        public int ConnectionsCreated => Volatile.Read(ref _connectionsCreated);
        public int ConnectionsDisposed => Volatile.Read(ref _connectionsDisposed);
        public int DisposeCount => Volatile.Read(ref _disposeCount);
        public string? LastCommandText { get; private set; }
        public int LastCommandTimeout { get; private set; }

        public override string ConnectionString => "Host=fake.internal;Password=super-secret-password";

        protected override DbConnection CreateDbConnection()
        {
            Interlocked.Increment(ref _connectionsCreated);
            return new FakeDbConnection(this);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref _disposeCount);
            }

            base.Dispose(disposing);
        }

        private void RecordConnectionDisposed() => Interlocked.Increment(ref _connectionsDisposed);
        private void RecordCommand(string text, int timeout)
        {
            LastCommandText = text;
            LastCommandTimeout = timeout;
        }

        private sealed class FakeDbConnection(FakeDbDataSource owner) : DbConnection
        {
            private ConnectionState _state = ConnectionState.Closed;

            [AllowNull]
            public override string ConnectionString { get; set; } = owner.ConnectionString;
            public override string Database => "fake";
            public override string DataSource => "fake";
            public override string ServerVersion => "16.0";
            public override ConnectionState State => _state;

            public override void Open() => _state = ConnectionState.Open;

            public override async Task OpenAsync(CancellationToken cancellationToken)
            {
                if (owner.OnOpenConnectionAsync is not null)
                {
                    await owner.OnOpenConnectionAsync(cancellationToken);
                }

                _state = ConnectionState.Open;
            }

            public override void Close() => _state = ConnectionState.Closed;
            public override void ChangeDatabase(string databaseName) { }
            protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
            protected override DbCommand CreateDbCommand() => new FakeDbCommand(owner);

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    owner.RecordConnectionDisposed();
                }

                base.Dispose(disposing);
            }
        }

        private sealed class FakeDbCommand(FakeDbDataSource owner) : DbCommand
        {
            [AllowNull]
            public override string CommandText { get; set; } = string.Empty;
            public override int CommandTimeout { get; set; }
            public override CommandType CommandType { get; set; }
            public override bool DesignTimeVisible { get; set; }
            public override UpdateRowSource UpdatedRowSource { get; set; }
            protected override DbConnection? DbConnection { get; set; }
            protected override DbParameterCollection DbParameterCollection => throw new NotSupportedException();
            protected override DbTransaction? DbTransaction { get; set; }

            public override void Cancel() { }
            public override int ExecuteNonQuery() => 0;
            public override object ExecuteScalar() => 1;

            public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                owner.RecordCommand(CommandText, CommandTimeout);
                return Task.FromResult<object?>(1);
            }

            public override void Prepare() { }
            protected override DbParameter CreateDbParameter() => throw new NotSupportedException();
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Eterna.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
