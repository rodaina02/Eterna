# Domain guidance

- Keep entities, value rules, and domain enums independent of ASP.NET Core, EF Core, Npgsql, Web, and Infrastructure.
- Keep persistence mapping outside Domain. Add business behavior only when it is a domain invariant; do not move transport or configuration concerns here.
- Preserve the existing nullable-enabled .NET 10 conventions and inspect Application consumers before changing public domain contracts.
