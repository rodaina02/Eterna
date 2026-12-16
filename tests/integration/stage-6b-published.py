"""Windows Stage 6B probe. See docs/stage-6b-published-integration-report.md.
Run only on a clean reviewed publish plus reviewed EF scripts in a new .stage6b-<uuid>.
No caller-supplied database endpoint, server, or credential is accepted.
"""
from contextlib import contextmanager
from pathlib import Path
from threading import Event, Thread
import ctypes
import html
import http.client
import json
import os
import re
import secrets
import shutil
import socket
import stat
import subprocess as sp
import sys
import tempfile
import time
import urllib.parse
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
RUN = Path(sys.argv[1]).resolve()
if sys.platform != "win32" or not __debug__ or RUN.parent != ROOT or not re.fullmatch(r"\.stage6b-[a-f0-9]{32}", RUN.name):
    raise SystemExit("Use a disposable Windows Stage 6B directory.")
PUB = RUN / "publish"
PG = Path(os.environ["ProgramFiles"]) / "PostgreSQL/16/bin"
IIS = Path(os.environ["ProgramFiles"]) / "IIS Express"
DOTNET = Path(shutil.which("dotnet")).resolve()
DB = "eterna_s6b"
HOST = "127.0.0.1"
used = {5432}
base = {k: v for k, v in os.environ.items() if k.upper() in (
    "SYSTEMROOT", "WINDIR", "COMSPEC", "PATH", "PROGRAMFILES", "PROGRAMFILES(X86)",
    "PROGRAMDATA", "SYSTEMDRIVE", "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS", "PATHEXT")}
hidden = sp.STARTUPINFO()
hidden.dwFlags |= sp.STARTF_USESHOWWINDOW
hidden.wShowWindow = 0
ctypes.windll.kernel32.SetErrorMode(0x8003)


def port(iis=False):
    while True:
        with socket.socket() as s:
            # Use a high unprivileged port below the Windows dynamic range for IIS Express.
            try:
                s.bind((HOST, 20000 + secrets.randbelow(20000) if iis else 0))
            except OSError as exc:
                if iis and exc.winerror == 10048:
                    continue
                raise
            n = s.getsockname()[1]
            if n not in used:
                used.add(n)
                return n


def closed(n):
    with socket.socket() as s:
        s.settimeout(8)
        assert s.connect_ex((HOST, n)) == 10061, f"Port {n} did not refuse connection"


def run(args, env=None, data=None, timeout=90):
    r = sp.run(args, env=env or base, input=data or "", capture_output=True, text=True,
               encoding="utf-8", errors="replace", timeout=timeout, creationflags=sp.CREATE_NO_WINDOW)
    if r.returncode:
        # Never log SQL, generated passwords, key XML or certificate data.
        code = re.search(r"\b(?:CS\d+|[0-9]{2}[A-Z0-9]{3})\b", r.stderr + r.stdout)
        raise RuntimeError(f"{Path(args[0]).name} exit {r.returncode}, code {code[0] if code else 'unknown'}")
    return r.stdout.strip()


def certificates():
    cmd = r"""
$ErrorActionPreference='Stop'
foreach($offset in 1,1,-1){
    $key=[Security.Cryptography.RSA]::Create(2048)
    $req=[Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=Stage6B',$key,
        [Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $now=[DateTimeOffset]::UtcNow
    $cert=$req.CreateSelfSigned($now.AddDays(-2),$now.AddDays($offset))
    $password=[guid]::NewGuid().ToString('N')
    $bytes=$cert.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx,$password)
    @{CertificateBase64=[Convert]::ToBase64String($bytes);CertificatePassword=$password} | ConvertTo-Json -Compress
    $cert.Dispose()
    $key.Dispose()
}
"""
    return [json.loads(line) for line in run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", cmd]).splitlines()]


def pg(name):
    return str(PG / (name + ".exe"))


def server(start):
    args = [pg("pg_ctl"), "-D", data_dir, "-w"]
    if start:
        closed(dbport)
        # A detached Windows postmaster may hold inherited pipes open indefinitely.
        sp.run(args + ["-l", work / "postgres.log", "-o", f"-h {HOST} -p {dbport}", "start"],
               stdin=sp.DEVNULL, stdout=sp.DEVNULL, stderr=sp.DEVNULL, env=base,
               check=True, timeout=90, creationflags=sp.CREATE_NO_WINDOW)
        print("PostgreSQL started", dbport)
    else:
        run(args + ["-m", "fast", "stop"])
        closed(dbport)
        print("PostgreSQL stopped, listener closed", dbport)


def sql(statement="", db=DB, user="postgres", file=None, timeout=90):
    assert db in (DB, "postgres") and user in pw
    canonical = data_dir.as_posix().replace("'", "''")
    # Same-session guard before writes, including the first CREATE DATABASE.
    # Only the superuser can inspect data_directory. The other two logins use
    # run-specific SCRAM passwords and the same verified loopback listener.
    path_guard = f" OR lower(replace(current_setting('data_directory'),chr(92),'/')) <> lower('{canonical}')" if user == "postgres" else ""
    guard = f"""DO $guard$ BEGIN
    IF current_database() <> '{db}' OR current_user <> '{user}' OR inet_server_addr() <> inet '{HOST}'
       OR inet_server_port() <> {dbport} OR current_setting('server_version_num') <> '160006'{path_guard}
    THEN RAISE EXCEPTION 'Wrong target'; END IF; END $guard$;"""
    args = [pg("psql"), "-X", "-qAtw", "-v", "ON_ERROR_STOP=1", "-v", "VERBOSITY=verbose",
            "-h", HOST, "-p", str(dbport), "-d", db, "-U", user, "-c", guard, "-f", file or "-"]
    return run(args, base | {"PGPASSWORD": pw[user], "PGCLIENTENCODING": "UTF8"}, statement, timeout)


def provision():
    assert run([pg("postgres"), "--version"]).endswith("16.6")
    f = work / "init.pw"
    f.write_text(pw["postgres"], encoding="ascii")
    run([pg("initdb"), "-D", data_dir, "-U", "postgres", "--encoding=UTF8", "--no-locale",
         "--auth=scram-sha-256", "--pwfile=" + str(f)])
    f.unlink()
    server(True)
    sql("CREATE DATABASE " + DB, "postgres")
    sql(file=ROOT / "database/production/01-roles-and-schemas.sql")
    for name in ("eterna_migrator", "eterna_app"):
        sql(f"ALTER ROLE {name} PASSWORD '{pw[name]}';")
    print("Verified 16.6, isolated DB, Step 1 OK")


def migrate():
    for ctx in ("EternaDbContext", "DataProtectionKeyContext"):
        sql(file=RUN / (ctx + ".sql"), user="eterna_migrator")
    for script in ("02-application-permissions.sql", "03-data-protection-permissions.sql"):
        sql(file=ROOT / "database/production" / script, user="eterna_migrator")
    assert sql('''SELECT count(*) FROM public."__EFMigrationsHistory";
        SELECT count(*) FROM data_protection."__EFMigrationsHistory";
        SELECT count(*) FROM public."Clients"; SELECT count(*) FROM public."ContactSubmissions";
        SELECT count(*) FROM data_protection."DataProtectionKeys";''').split() == ["1", "1", "0", "0", "0"]
    sql('''INSERT INTO public."Clients" ("Id","Name","Slug","Industry","Services","Technologies",
        "Featured","DisplayOrder","IsActive","CreatedAt","UpdatedAt") VALUES
        (gen_random_uuid(),'StageSixSynthetic','cudds','Test','{}','{}',true,1,true,now(),now());''', user="eterna_migrator")
    print("Both migrations and 02/03 OK, histories 1/1, empty tables before synthetic row")


def request(n, path, form=None, cookie=None):
    conn = http.client.HTTPConnection(HOST, n, timeout=12)
    headers = {"Host": f"localhost:{n}"}
    if cookie:
        headers["Cookie"] = cookie
    if form is not None:
        headers["Content-Type"] = "application/x-www-form-urlencoded"
    try:
        conn.request("POST" if form is not None else "GET", path,
                     urllib.parse.urlencode(form) if form is not None else None, headers)
        resp = conn.getresponse()
        body = resp.read()
        return resp.status, body, resp.headers
    finally:
        conn.close()


def stop(proc):
    if proc.stdin is not None:
        # Ask the IIS Express console host to quit, rather than sending the
        # Kestrel console signal to a native in-process worker.
        try:
            proc.stdin.write(b"Q\r\n")
            proc.stdin.flush()
            proc.wait(timeout=15)
            return
        except (BrokenPipeError, sp.TimeoutExpired):
            print("IIS quit unavailable, falling back to private console signal")
    # Target only the hidden private console created for this one worker.
    signal = """import ctypes,sys
k=ctypes.windll.kernel32
k.FreeConsole()
if not k.AttachConsole(int(sys.argv[1])): sys.exit(2)
k.SetConsoleCtrlHandler(None, True)
sys.exit(0 if k.GenerateConsoleCtrlEvent(0,0) else 3)"""
    sp.run([sys.executable, "-c", signal, str(proc.pid)], creationflags=sp.CREATE_NO_WINDOW)
    try:
        proc.wait(timeout=18)
    except sp.TimeoutExpired:
        proc.terminate()
        proc.wait(timeout=10)
        raise RuntimeError("Graceful shutdown timed out")


def iis_args(n):
    template = IIS / "config/templates/PersonalWebServer/applicationhost.config"
    config = ET.parse(template)
    sites = config.find("./system.applicationHost/sites")
    site = sites.find("site")
    assert len(sites.findall("site")) == len(site.findall("./bindings/binding")) == 1
    site.find("application").set("applicationPool", "ProbePool")
    copy = work / "iis-publish"
    shutil.copytree(PUB, copy)
    site.find("application/virtualDirectory").set("physicalPath", str(copy))
    site.find("bindings/binding").set("bindingInformation", f"{HOST}:{n}:")
    ET.SubElement(config.find("./system.applicationHost/applicationPools"), "add",
                  name="ProbePool", managedRuntimeVersion="", managedPipelineMode="Integrated")
    cfg = work / "applicationhost.config"
    config.write(cfg, encoding="utf-8", xml_declaration=True)
    return [IIS / "iisexpress.exe", "/config:" + str(cfg), "/site:WebSite1", "/systray:false", "/trace:info"]


def mail_fixture():
    # Compile an external hosting startup only for contact tests. The published
    # assembly and its service/adapter are unchanged. No forwarding handler.
    fixture = work / "LocalMail.cs"
    fixture.write_text("""
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.AspNetCore.Hosting;
[assembly: HostingStartup(typeof(LocalMail))]
public class StartupHook { public static void Initialize() {} }
public class LocalMail : IHostingStartup {
    public void Configure(IWebHostBuilder builder) {
        builder.ConfigureServices(services => {
            services.PostConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = new Sink()));
            Console.WriteLine("S6B_LOCAL_MAIL_REGISTERED");
        });
    }
}
public class Sink : HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct) {
        if (req.Method != HttpMethod.Post || req.RequestUri.AbsoluteUri != "https://api.resend.com/emails")
            throw new InvalidOperationException("Unexpected request");
        var status = Environment.GetEnvironmentVariable("S6B_MAIL") == "ok" ? 200 : 503;
        Console.WriteLine("S6B_LOCAL_REPLY " + status);
        return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status));
    }
}
""", encoding="utf-8")
    sdk = run([DOTNET, "--version"])
    compiler = DOTNET.parent / "sdk" / sdk / "Roslyn/bincore/csc.dll"
    refs = [p for framework in ("Microsoft.NETCore.App.Ref", "Microsoft.AspNetCore.App.Ref")
            for p in (DOTNET.parent / "packs" / framework / "10.0.16/ref/net10.0").glob("*.dll")]
    rsp = work / "compile.rsp"
    rsp.write_text("\n".join(f'/r:"{p}"' for p in refs))
    run([DOTNET, compiler, "/nologo", "/target:library", "/out:" + str(work / "LocalMail.dll"),
         "@" + str(rsp), fixture])


def config(n, env, cert, previous, mail):
    options = base | {
        "ASPNETCORE_ENVIRONMENT": env, "DOTNET_ENVIRONMENT": env,
        "ASPNETCORE_URLS": f"http://{HOST}:{n}", "APPDATA": str(work), "USERPROFILE": str(work),
        "LOCALAPPDATA": str(work), "IIS_USER_HOME": str(work), "TMP": str(work), "TEMP": str(work),
        "Database__AutoInitializeInDevelopment": "false",
        "ConnectionStrings__DefaultConnection": f"Host={HOST};Port={dbport};Database={DB};Username=eterna_app;"
            f"Password={pw['eterna_app']};SSL Mode=Disable;Pooling=true;Maximum Pool Size=5;Timeout=2;Command Timeout=3",
        "DataProtection__PersistKeysToDatabaseInDevelopment": "true",
        "DataProtection__RecoveryRetryInterval": "00:00:01", "DataProtection__MaintenanceInterval": "00:00:05",
        "Site__CanonicalBaseUrl": f"http://localhost:{n}", "Contact__IpHashSecret": contact_secret,
        "Resend__ApiKey": "", "Resend__FromEmail": "sender@example.invalid",
        "Resend__NotificationEmail": "sink@example.invalid", "HTTPS_PROXY": "http://127.0.0.1:1",
        "HTTP_PROXY": "http://127.0.0.1:1", "NO_PROXY": "localhost,127.0.0.1"}
    for prefix, bundle in (("", cert), ("PreviousCertificates__0__", previous)):
        for key, value in (bundle or {}).items():
            options["DataProtection__" + prefix + key] = value
    if mail:
        options.update(DOTNET_STARTUP_HOOKS=str(work / "LocalMail.dll"),
                       ASPNETCORE_HOSTINGSTARTUPASSEMBLIES="LocalMail", S6B_MAIL=mail, Resend__ApiKey=mail_secret)
    return options


@contextmanager
def app(label, cert=None, previous=None, env="Development", mail=None, iis=False, overrides=None, failure=None):
    n = port(iis)
    log = work / f"{n}.log"
    settings = config(n, env, cert, previous, mail) | (overrides or {})
    args = iis_args(n) if iis else [DOTNET, "Eterna.Web.dll"]
    started = time.monotonic()
    with log.open("wb") as output:
        # Keep IIS Express input open and the private console hidden.
        proc = sp.Popen(args, cwd=PUB, stdout=output,
                        stderr=sp.STDOUT, stdin=sp.PIPE if iis else sp.DEVNULL,
                        env=settings, startupinfo=hidden, creationflags=sp.CREATE_NEW_CONSOLE)
    try:
        if failure:
            proc.wait(timeout=30)
            assert proc.returncode != 0 and failure in log.read_text(errors="replace"), label
        else:
            # Distinguish a refused binding from a slow cold-start response.
            # Keep the existing deadlines and never print response or exception text.
            attempts = 0
            errors = {}
            while time.monotonic() - started < 35 and proc.poll() is None:
                attempts += 1
                try:
                    status = request(n, "/health/live")[0]
                    if status == 200:
                        break
                    raise RuntimeError(f"{label} live HTTP {status}")
                except OSError as exc:
                    kind = type(exc).__name__
                    errors[kind] = errors.get(kind, 0) + 1
                    time.sleep(0.1)
            else:
                print(label, "startup ms", round(1000*(time.monotonic()-started)),
                      "attempts", attempts, "errors", errors, "process exit", proc.poll())
                raise RuntimeError(label + " never became live")
            print(label, n, "live ms", round(1000*(time.monotonic()-started)),
                  "attempts", attempts, "errors", errors)
            if mail:
                assert "S6B_LOCAL_MAIL_REGISTERED" in log.read_text(errors="replace"), "No handler, refusing contact POST"
        yield (n, proc) if iis else n
    finally:
        if iis:
            print(f"IIS before cleanup t={time.monotonic():.3f}, pid={proc.pid}, poll={proc.poll()}")
        if proc.poll() is None:
            stop(proc)
        if iis:
            print(f"IIS exit confirmed t={time.monotonic():.3f}, pid={proc.pid}, exit={proc.returncode}")
        if failure:
            with socket.socket() as check:
                check.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
                check.bind((HOST, n))
        else:
            closed(n)
        lines = log.read_text(errors="replace")
        if any(secret in lines for secret in sensitive):
            raise RuntimeError("Sensitive log content detected")
        if iis:
            print("IIS diagnostics", re.findall(
                r"0x[0-9a-fA-F]{8}|[Aa]ccess is denied|[Ff]ailed to register URL|[Ss]uccessfully registered URL|"
                r"IIS Express is running|[Cc]annot read configuration file|[Ff]ailed to bind|[Ee]rror code: \d+",
                lines)[:25])
        print(label, n, "exit", proc.returncode, "closed", "shutdown", "shutting down" in lines.lower(),
              "mail replies", re.findall(r"S6B_LOCAL_REPLY (\d+)", lines))
        if "ObjectDisposedException" in lines or (proc.returncode and not failure):
            print("sanitized diagnostics", re.findall(r"\w+Exception|0x[0-9a-fA-F]{8}|at Eterna\.[\w.]+|:line \d+", lines)[:35])
        assert "ObjectDisposedException" not in lines
        if iis and not failure:
            assert "unhandled exception" not in lines.lower(), "IIS reported an unhandled exception"
        if not failure:
            assert proc.returncode == 0 and (iis or "shutting down" in lines.lower()), "Unclean shutdown"
        if mail:
            assert re.findall(r"S6B_LOCAL_REPLY (\d+)", lines) == (["200", "200"] if mail == "ok" else ["503"])


def negatives():
    sentinel = "Host=stage6b.invalid;Port=1;Database=s6b;Username=eterna_app;SSL Mode=Require"
    for env in ("Production", "Staging"):
        for label, connection, cert, reason in [
            ("missing", "", None, "not configured"),
            ("malformed", "Invalid-Key=invalid", None, "is invalid"),
            ("localhost", sentinel.replace("stage6b.invalid", "localhost"), None, "cannot target localhost"),
            ("loopback", sentinel.replace("stage6b.invalid", HOST), None, "cannot target localhost"),
            ("tls", sentinel.replace("Require", "Disable"), None, "must require SSL/TLS"),
            ("pool", sentinel + ";Pooling=false", None, "must enable connection pooling"),
            ("no-cert", sentinel, None, "CertificateBase64 is required"),
            ("bad-base64", sentinel, {"CertificateBase64": "!"}, "not valid Base64"),
            ("wrong-password", sentinel, first | {"CertificatePassword": "invalid"}, "could not be loaded"),
            ("expired", sentinel, expired, "certificate is expired")]:
            with app(env + "-" + label, cert, env=env, overrides={"ConnectionStrings__DefaultConnection": connection},
                     failure=reason):
                pass


def health(n, expected=200):
    for route in ("/health", "/health/live"):
        code, body, _ = request(n, route)
        assert code == 200 and json.loads(body) == {"status": "healthy"}
    code, body, _ = request(n, "/health/ready")
    obj = json.loads(body)
    assert set(obj) == {"status", "checks"} and set(obj["checks"]) == {"database", "dataProtection"}
    assert obj["status"] in ("ready", "unready") and obj["checks"]["database"] in ("healthy", "unhealthy")
    assert obj["checks"]["dataProtection"] in ("healthy", "database_unavailable", "initializing", "undecryptable_key_ring")
    print("live 200/200 ready", code, obj)
    assert code == expected
    if expected == 200:
        assert obj == {"status": "ready", "checks": {"database": "healthy", "dataProtection": "healthy"}}
    return obj["checks"]


def smoke(n):
    pages = ["/", "/about", "/services", "/work", "/technologies", "/industries", "/contact", "/privacy"]
    for path in pages + ["/design-system", "/robots.txt", "/sitemap.xml", "/stage6b-missing-route"]:
        code, body, headers = request(n, path)
        print(path, code, len(body))
        assert code == (404 if path == "/stage6b-missing-route" else 200) and body, path
        if path == "/":
            assert b"StageSixSynthetic" in body
            for link in pages[1:7]:
                assert f'href="{link}"'.encode() in body, link
            print("home canonical", f"http://localhost:{n}".encode() in body, "noindex", b"noindex" in body.lower())
        if path in ("/services", "/work"):
            links = re.findall(r'href="(?:' + path + r')?#([^"]+)"', body.decode())
            ids = re.findall(r'\bid="([^"]+)"', body.decode())
            print(path, "fragment targets", len(set(links)), "missing", sorted(set(links)-set(ids)))
            assert links and set(links) <= set(ids)
        if path == "/robots.txt":
            assert b"Allow: /" in body and f"http://localhost:{n}/sitemap.xml".encode() in body
        if path == "/sitemap.xml":
            assert {e.text for e in ET.fromstring(body).iter() if e.tag.endswith("loc")} == {
                f"http://localhost:{n}{p}" for p in pages[:7]}
    counts = {}
    for file in (PUB / "wwwroot").rglob("*"):
        if file.suffix.lower() in (".css", ".js", ".jpg", ".png", ".otf"):
            path = "/" + file.relative_to(PUB / "wwwroot").as_posix()
            code, body, headers = request(n, urllib.parse.quote(path))
            assert code == 200 and body and body == file.read_bytes(), path
            counts[file.suffix] = counts.get(file.suffix, 0) + 1
    print("HTTP assets exact", counts)


def token(n):
    code, body, h = request(n, "/contact")
    match = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', body.decode())
    cookie = next(c for c in h.get_all("Set-Cookie") if "Antiforgery" in c)
    assert code == 200 and match and "httponly" in cookie.lower() and "samesite=strict" in cookie.lower()
    return html.unescape(match[1]), cookie.split(";")[0]


def contact(n, pair, valid=False):
    form = {"Name": "Synthetic Probe", "Email": "probe@example.invalid", "Service": "Website",
            "Message": "Synthetic project for integration validation."} if valid else {"Name": "", "Email": "bad"}
    form["__RequestVerificationToken"] = pair[0]
    code, body, h = request(n, "/contact", form, pair[1])
    if not valid:
        assert code == 200 and b"Enter your name." in body and b"Enter a valid email." in body
    return code, body, h


def ring():
    return sql('''SELECT count(*),bool_and("Xml" LIKE '%encryptedSecret%' AND "Xml" LIKE '%CipherValue%'
        AND "Xml" NOT LIKE '%<masterKey%'),md5(string_agg("Xml",'' ORDER BY "Id"))
        FROM data_protection."DataProtectionKeys";''')


def totals():
    return sql('''SELECT count(*),count(*) FILTER (WHERE "EmailSent" AND "EmailSentAt" IS NOT NULL)
        FROM public."ContactSubmissions";''')


def check_disconnected():
    assert sql("SELECT count(*) FROM pg_stat_activity WHERE datname=current_database() AND usename='eterna_app'") == "0"
    print("Kestrel stopped, zero runtime sessions")


def exercise(lifecycle_only=False):
    if not lifecycle_only:
        with app("missing-tables", first, failure="Data Protection key store could not be read"):
            pass
        assert sql("""SELECT count(*) FROM pg_tables WHERE schemaname IN ('public','data_protection')""") == "0"
    migrate()
    with app("bootstrap", first) as n:
        health(n)
        stamp = ring()
        assert stamp.startswith("1|t|"), "Initial key encryption check"
        print("pool", sql("SELECT usename,count(*) FROM pg_stat_activity WHERE datname=current_database() AND usename='eterna_app' GROUP BY usename"))
        original = token(n)
        assert request(n, "/contact", {"Name": "Invalid"}, original[1])[0] == 400
        contact(n, original)
        assert totals() == "0|0"
        if not lifecycle_only:
            smoke(n)
            with app("second-instance", first) as m:
                health(m)
                contact(m, original)
        server(False)
        assert health(n, 503)["database"] == "unhealthy"
        server(True)
        assert sql("SELECT 1") == "1"
        deadline = time.monotonic() + 30
        while request(n, "/health/ready")[0] != 200:
            if time.monotonic() > deadline:
                raise RuntimeError("No readiness recovery")
            time.sleep(0.2)
        health(n)
        assert ring() == stamp
    if lifecycle_only:
        check_disconnected()
    with app("restart", first) as n:
        health(n)
        contact(n, original)
        assert stamp == ring()
    if lifecycle_only:
        check_disconnected()
        print("Kestrel lifecycle and antiforgery continuity OK")
        return
    with app("wrong-cert", second, failure="Existing Data Protection key ring cannot be decrypted"):
        pass
    assert stamp == ring()
    with app("overlap", second, first) as n:
        health(n)
        contact(n, original)
        assert stamp == ring()
    sql("""INSERT INTO data_protection."DataProtectionKeys" ("FriendlyName","Xml") VALUES ('synthetic-broken','<broken');""")
    corrupted = ring()
    with app("corrupt", first, failure="Existing Data Protection key ring cannot be decrypted"):
        pass
    assert ring() == corrupted
    sql("""DELETE FROM data_protection."DataProtectionKeys" WHERE "FriendlyName"='synthetic-broken';""")
    assert ring() == stamp
    with app("recovered", first) as n:
        health(n)
        contact(n, original)
    for mode in ("ok", "reject"):
        with app("contact-" + mode, first, mail=mode) as n:
            pair = token(n)
            code, body, headers = contact(n, pair, True)
            print("contact", mode, code, "stored|sent", totals())
            if mode == "ok":
                assert code == 302 and headers.get("Location") == "/contact" and totals() == "1|1"
                cookies = "; ".join([pair[1]] + [c.split(";")[0] for c in headers.get_all("Set-Cookie")])
                assert b"Project received." in request(n, "/contact", cookie=cookies)[1]
            else:
                assert code == 200 and b"could not be completed" in body and b"Resend" not in body and totals() == "2|1"
    assert ring() == stamp
    print("Kestrel integration complete")
    if "--integration-only" not in sys.argv:
        check_iis(original, stamp)


def iis_express_shutdown_accepted(deadline, marker, zero, exited, exit_code,
                                   listener_closed, cleanup_requested):
    return (not cleanup_requested and exit_code == 0
            and all(value is not None and 0 <= value <= deadline
                    for value in (marker, zero, exited, listener_closed)))


def observe_offline(n, proc):
    stop_polling = Event()
    observations = {}
    statement = """SELECT state, wait_event_type, wait_event, count(*)
                   FROM pg_stat_activity
                   WHERE datname=current_database() AND usename='eterna_app'
                   GROUP BY 1,2,3 ORDER BY 1,2,3"""
    offline = work / "iis-publish/app_offline.htm"
    event_env = base | {"ETERNA_IIS_PATH": str(offline.parent) + chr(92),
                        "ETERNA_IIS_PID": str(proc.pid)}
    event_query = r"""
$events = Get-WinEvent -FilterHashtable @{
    LogName='Application'; ProviderName='IIS Express AspNetCore Module V2'
    Id=1012; StartTime=(Get-Date).AddMinutes(-2)
} -ErrorAction SilentlyContinue
$match = $events | Where-Object {
    $_.ProcessId -eq [int]$env:ETERNA_IIS_PID -and
    $_.Message.Contains($env:ETERNA_IIS_PATH) -and $_.Message.Contains('app_offline.htm')
} | Select-Object -First 1
if ($match) { $match.RecordId }
"""
    with offline.open("x", encoding="ascii") as marker:
        marker.write("S6B_OFFLINE")
    created = time.monotonic()
    deadline = 25
    print(f"Offline marker closed t=+0.000s, acceptance deadline +{deadline}s")

    def elapsed():
        return time.monotonic() - created

    def record(name):
        return observations.setdefault(name, elapsed())

    def observe_sessions():
        previous = None
        while not stop_polling.is_set():
            try:
                rows = sql(statement, timeout=3)
                count = sum(int(row.rsplit("|", 1)[1]) for row in rows.splitlines())
                if count == 0:
                    record("zero")
                if rows != previous:
                    print(f"Offline PostgreSQL t=+{elapsed():.3f}s, sessions={count}, state/wait={rows.splitlines()}")
                previous = rows
            except (OSError, RuntimeError, sp.TimeoutExpired) as exc:
                print(f"Offline PostgreSQL t=+{elapsed():.3f}s, error={type(exc).__name__}")
            stop_polling.wait(0.2)

    def observe_http():
        while not stop_polling.is_set():
            requested = elapsed()
            record("first_http")
            try:
                code, body, _ = request(n, "/health/live")
                marked = code == 503 and b"S6B_OFFLINE" in body
                if marked:
                    record("marked_503")
                print(f"Offline HTTP t=+{requested:.3f}s, duration={elapsed()-requested:.3f}, status={code}, marker={marked}")
            except (OSError, http.client.HTTPException) as exc:
                print(f"Offline HTTP t=+{requested:.3f}s, duration={elapsed()-requested:.3f}, error={type(exc).__name__}")
            stop_polling.wait(0.2)

    def observe_ancm():
        while not stop_polling.is_set():
            try:
                event_id = run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", event_query],
                               env=event_env, timeout=4)
                if event_id.isdecimal():
                    print(f"ANCM event 1012 record={event_id}, pid={proc.pid}, t=+{record('ancm'):.3f}s")
                    return
            except (OSError, RuntimeError, sp.TimeoutExpired) as exc:
                print(f"Offline ANCM t=+{elapsed():.3f}s, error={type(exc).__name__}")
            stop_polling.wait(0.2)

    def observe_listener():
        previous = None
        while not stop_polling.is_set():
            with socket.socket() as listener:
                # Windows can take about two seconds to report loopback refusal.
                listener.settimeout(3)
                result = listener.connect_ex((HOST, n))
            if result != previous:
                print(f"Offline listener t=+{elapsed():.3f}s, connect_result={result}")
                previous = result
            if result == 10061:
                record("listener_closed")
                return
            stop_polling.wait(0.2)

    workers = [Thread(target=observe) for observe in
               (observe_http, observe_sessions, observe_ancm, observe_listener)]
    for worker in workers:
        worker.start()
    accepted = False
    exit_code = None
    try:
        while elapsed() <= deadline:
            exit_code = proc.poll()
            if exit_code is not None:
                record("exit")
            # Cleanup runs only after this observer returns or raises.
            accepted = iis_express_shutdown_accepted(
                deadline, observations.get("ancm"), observations.get("zero"),
                observations.get("exit"), exit_code, observations.get("listener_closed"),
                cleanup_requested=False)
            if accepted or exit_code not in (None, 0):
                break
            stop_polling.wait(0.05)
    finally:
        stop_polling.set()
        for worker in workers:
            worker.join()
    print(f"Offline result seconds={observations}, exit={exit_code}, "
          f"cleanup_signal_before_acceptance=False, accepted={accepted}")
    if not accepted:
        raise RuntimeError("IIS Express natural offline shutdown not demonstrated")


def check_iis(original, stamp):
    assert (IIS / "iisexpress.exe").is_file(), "IIS Express is unavailable"
    with app("iis-express", first, iis=True) as (n, proc):
        health(n)
        print(f"IIS healthy liveness and readiness t={time.monotonic():.3f}")
        assert b"StageSixSynthetic" in request(n, "/")[1]
        contact(n, original)
        assert stamp == ring()
        print("IIS Express live, ready, catalog, antiforgery and key continuity OK")
        observe_offline(n, proc)


def retry_readonly(function, path, error):
    item = Path(path)
    if not isinstance(error, PermissionError) or not item.resolve().is_relative_to(work) or item.is_junction() or item.is_symlink():
        raise error
    os.chmod(item, stat.S_IWRITE)
    function(path)


if __name__ == "__main__":
    work = Path(tempfile.mkdtemp(prefix="fixture-", dir=RUN))
    data_dir = work / "data"
    dbport = port()
    pw = {name: secrets.token_hex(32) for name in ("postgres", "eterna_app", "eterna_migrator")}
    contact_secret, mail_secret = secrets.token_hex(32), secrets.token_hex(32)
    base.update(TMP=str(work), TEMP=str(work), APPDATA=str(work), USERPROFILE=str(work),
                DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    try:
        first, second, expired = certificates()
        sensitive = [*pw.values(), contact_secret, mail_secret, *first.values(), *second.values(), *expired.values()]
        if "--lifecycle-only" in sys.argv:
            provision()
            exercise(lifecycle_only=True)
        elif "--iis-only" in sys.argv:
            assert (IIS / "iisexpress.exe").is_file()
            provision()
            migrate()
            with app("iis-baseline", first) as n:
                original = token(n)
                stamp = ring()
                assert stamp.startswith("1|t|")
            check_disconnected()
            check_iis(original, stamp)
        else:
            if "--integration-only" not in sys.argv:
                negatives()
            if "--startup-only" not in sys.argv:
                mail_fixture()
                provision()
                exercise()
    finally:
        if (data_dir / "postmaster.pid").exists():
            server(False)
        if work.resolve().parent == RUN and not (data_dir / "postmaster.pid").exists():
            shutil.rmtree(work, onexc=retry_readonly)
            print("Removed isolated fixture")
