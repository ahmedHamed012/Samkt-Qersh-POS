# Development guide

## Prerequisites
- Windows 10/11, **.NET 10 SDK** (pinned in `global.json`, currently 10.0.404).
- SQL Server LocalDB (comes with Visual Studio) for tests and development. SQL Server Express for an end-to-end check of the production login.
- Node.js (only for `tools/generate-strings.js`).

## Build and test
```powershell
dotnet build FishRestaurant.sln
dotnet test --solution FishRestaurant.sln
```
- Tests use **Microsoft.Testing.Platform** (`global.json` → `test.runner`) and xUnit v3.
- **Integration tests** create a throw-away database per run (`FishPosTest_<random>`) through the real Setup provisioning code and drop it afterwards. Server: `FISHPOS_TEST_SQL_SERVER`, default `(localdb)\MSSQLLocalDB`.
- Warnings are errors (`Directory.Build.props`). Package versions are central (`Directory.Packages.props`). Microsoft packages stay on the 10.0.x line (LTS).

## Solution layout
| Project | Role |
|---------|------|
| `FishRestaurant.Shared` | `Result`/`Error`, `AppPaths`. No business meaning. |
| `FishRestaurant.Domain` | Entities and pure rules (`User` lockout, `BusinessDateResolver`, …). No dependencies. |
| `FishRestaurant.Application` | Use-case services, ports, permissions, settings definitions. Every public `*Service` method calls `Demand…` first, or is `[AllowAnonymous]` (checked by `AuthorizationConventionTests`). |
| `FishRestaurant.Infrastructure` | EF Core (`AppDbContext`, migrations), repositories, PBKDF2 hashing, DPAPI, `station.json`, Serilog, `DatabaseProvisioner`. |
| `FishRestaurant.Desktop` | WPF POS (RTL). `App.xaml.cs` is the only composition root. |
| `FishRestaurant.Setup` | Minimal Setup tool (R-3). Runs elevated. |
| `FishRestaurant.StationAgent` | Windows-service host skeleton; workers arrive in Phase 4. |

## Running the app locally
1. Provision a database and register this PC: run **FishRestaurant.Setup** (it asks for administrator rights).
   - On a dev PC whose SQL Server accepts Windows authentication only (LocalDB), choose *Windows authentication*. Production uses the `fishpos_app` SQL login.
2. Create the first manager in Setup (step 3).
3. Run **FishRestaurant** (`src/FishRestaurant.Desktop`).

To keep dev data away from `%ProgramData%\FishRestaurant`, set `FISHPOS_DATA_DIR` to another folder for both Setup and the app (it holds `station.json` and `logs/`).

**This dev PC (2026-12-05):** LocalDB database `FishRestaurant_Dev` (Windows authentication), `FISHPOS_DATA_DIR` pointing at a temporary scratch folder (re-run Setup if it is gone), first manager `admin` / `Admin#2026` (development only; never use in production). Integration tests create and drop their own `FishPosTest_<guid>` databases.

## Database changes
```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project src/FishRestaurant.Infrastructure --startup-project src/FishRestaurant.Infrastructure --output-dir Persistence/Migrations
```
- Bump `SchemaVersions.Current` (Application/Platform) when a release adds migrations.
- New tables that hold history or money: add them to `DatabaseSecurityPolicy` (no-delete / append-only) and to the integration tests.
- Only Setup applies migrations. Desktop and the Agent refuse to run on a schema they don't support.

## UI strings
All user-facing text lives in `src/FishRestaurant.Desktop/Resources/Strings.resx` (Arabic). After adding a string, run `node tools/generate-strings.js` to regenerate `Strings.Designer.cs`. Error codes map to `Error_<CODE>` keys (for example `IAM-001` → `Error_IAM_001`).
