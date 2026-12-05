# Fish Restaurant POS & Management System — سمكة قرش

A Windows desktop POS and management system (WPF, .NET 10, SQL Server Express) for a two-floor fish restaurant. Floor 1 sells raw fish by weight and handles takeaway and delivery. Floor 2 serves indoor dining. One kitchen printer sits on Floor 2.

**Current phase:** 2 — Catalog & pricing, implemented (waiting for owner review). Phases 0 and 1 are approved.

Developers: start with the [development guide](docs/development.md).

## Phase 0 deliverables, in reading order
1. [Open questions & assumptions](docs/OPEN_QUESTIONS.md). **Start here.** These need your answers.
2. [Requirements specification](docs/architecture/01-requirements-specification.md): decisions, functional requirements, business rules, edge cases.
3. [Architecture](docs/architecture/02-architecture.md): solution structure, modules, communication between the two PCs, concurrency, security.
4. [Database ERD](docs/database/erd.md)
5. [Workflows & state machines](docs/workflows/workflows.md)
6. [Printing strategy](docs/architecture/03-printing-strategy.md)
7. [Installer & deployment](docs/deployment/installer-and-deployment.md)
8. [UI/UX design system](docs/architecture/04-design-system.md), derived from the menu in `menu/`.
9. [Phase plan](docs/PHASE_PLAN.md), including the proposed roadmap changes R-1…R-5.
10. [Architecture decisions (ADRs)](ARCHITECTURE_DECISIONS.md) · [Progress](PROJECT_PROGRESS.md) · [Known issues & risks](KNOWN_ISSUES.md)

The diagrams are Mermaid. They render on GitHub, in VS Code (with a Mermaid extension) and in most Markdown viewers.
