# VerticalSlices-AgenticAI-Demo

ASP.NET Core 10 minimal API organised as vertical slices (one file per use case), backed by PostgreSQL through EF Core. Customers, products and orders, versioned under `/api/v1`, documented with OpenAPI + Scalar.

## Run it

1. Copy `.env.example` to `.env`.
2. Start Postgres: `docker compose up db`
3. Run the **http** profile in Rider/VS (or `dotnet run --launch-profile http`) and open http://localhost:5039/scalar

Or run everything in Docker: `docker compose --profile app up --build`, then http://localhost:8080/scalar

The schema is created on startup with `EnsureCreated`. After model changes, reset the database with `docker compose down -v`.

## Learn more

- [Docs/ARCHITECTURE.md](Docs/ARCHITECTURE.md) — slice conventions, persistence, OpenAPI wiring, checks and known holes.
- `CLAUDE.md` — rules Claude Code follows in this repo.
- `.mcp.json` — MCP servers (Microsoft Learn, NuGet) for Claude Code.
