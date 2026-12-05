# MyAccountingApp

Aplicació de comptabilitat personal: importa extractes de bancs i brokers, els normalitza
i en calcula posicions (FIFO), P&L, resums anuals, préstecs i opcions.
.NET 9 Minimal API + Blazor WASM (MudBlazor) + dades en JSON, xifrables amb un vault.

## Arrencar

- Local: `dotnet run --project src/MyAccountingApp.Api --launch-profile MyAccountingApp.Api` → http://localhost:5000
- Docker: `docker compose up --build` → http://127.0.0.1:8080 (dades a `./data`)
- Abans d'un PR: `bash build/gate.sh` (build sense warnings, tests i cobertura ≥ 80%)

## Documentació

[Visió](docs/VISION.md) · [Arquitectura](docs/ARCHITECTURE.md) · [Dades i migracions](docs/MIGRATION.md) · [Roadmap](docs/ROADMAP.md) · [Mapa funcional i API](SUMMARY.md) · [Guia per a Claude Code](CLAUDE.md)
