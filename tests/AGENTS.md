# Test guidance

- Keep unit and integration tests isolated, deterministic, and aligned with the existing xUnit project conventions.
- Never point tests at production or other shared remote databases. Prefer in-memory/fake dependencies for unit tests; database integration requires an explicitly isolated local/test target.
- Static source assertions are not proof that PostgreSQL authorization, SQL transactions, Docker behavior, or production hosting work at runtime. State each test's evidence boundary.
- Add regression coverage when authorized to implement a defect fix; do not modify tests during documentation-only onboarding.
