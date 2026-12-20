# Application guidance

- Keep use cases, validation, DTOs, and service/repository abstractions independent of Web hosting and persistence implementations.
- Depend on Domain and abstractions; do not reference Infrastructure or Web. External I/O must be behind interfaces implemented by Infrastructure.
- Preserve existing FluentValidation and dependency-injection conventions. Keep privacy-sensitive contact handling and rate-limiting boundaries explicit.
