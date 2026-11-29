# SaigonBite – Team F1 (Part 3 implementation)

ASP.NET Core MVC on .NET 10, EF Core 10 Code-First with migrations, SQL Server (LocalDB for development), Bootstrap 5, xUnit. This is the Tier 3 stack from Part 1 (section 1.1.1).

This build contains:

- **The shared skeleton** the whole team builds on:
  - the 15-table database from the Part 2 ERD;
  - login with roles;
  - the layout and the EN / VI switch;
  - the audit log;
  - demo data.
- **UC2 Manage Hubs & Capacity and report R2 Hub Utilization**, owned by Nguyen Minh Duc (523C0007).

The menu items for UC1 / UC4 (523C0021) and UC3 / UC5 / UC6 / R1 (523K0043) are greyed out. Each teammate adds their own controllers, views and services in the places listed below.

## Run it

You need the .NET 10 SDK and SQL Server LocalDB. Both come with Visual Studio 2022 or later, with the "ASP.NET and web development" workload.

```bash
dotnet run --project src/SaigonBite.Web --launch-profile http
```

Then open http://localhost:5260.

- **First start:** the app applies the EF Core migrations to `(localdb)\MSSQLLocalDB`, database `SaigonBite`. In Development it also loads the demo data, which takes about 10 seconds.
- **Reset the demo data:**

  ```bash
  dotnet ef database drop -f --project src/SaigonBite.Data --startup-project src/SaigonBite.Web
  ```

  Then start the app again.
- **Another SQL Server:** change `ConnectionStrings:SaigonBite` in `src/SaigonBite.Web/appsettings.json`.

### Demo accounts

All demo accounts share one password: the `Seed:DemoPassword` value in `src/SaigonBite.Web/appsettings.Development.json`.

| Role | Sign in with |
|---|---|
| System Admin (Duc) | `admin@saigonbite.test` |
| Second Admin, for the concurrency demo | `admin2@saigonbite.test` |
| Kitchen Staff, Pho Express Hub | `kitchen.phoexpress@saigonbite.test` |
| Shipper | `shipper1@saigonbite.test` … `shipper4@saigonbite.test` |
| Local Customer | `0901234567` |
| Foreign Tourist | `emma.tourist@saigonbite.test` |

### Demo data

`DbSeeder` produces the same data on every run, relative to today:

- 6 brands and 300 menu items.
- 10 hubs. Cho Lon Hub is deactivated, so you can show that deactivated hubs stay in R2.
- About 1,000 past orders over the last 30 days. Each has a price snapshot, a payment and its full status history.
- Live orders for today that reproduce the loads in the Part 2 mockups:
  - Pho Express Hub: 20%, Quiet.
  - Banh Mi Corner Hub: 62%, Normal.
  - Saigon Central Hub: 94%, Full, with 59 unfinished orders, so deactivation is refused.

## Tests

```bash
dotnet test tests/SaigonBite.Tests
```

There are 88 test cases. Each test creates its own LocalDB database and drops it afterwards, so the demo database is never touched. The results from the last run are in `TestResults/`: `summary.txt`, `test_output.txt` and the `.trx` file.

| Area | Tests | What they cover |
|---|---|---|
| `HubLoadCalculatorTests` | TC-LOAD-01…19 | EP/BVA on BR7 (Quiet below 30%) and BR8 (Full at 90% or more), the FR9 worked example, capacity 1 and 200, and thresholds that fall between whole orders (A-06) |
| `HubServiceTests` | TC-HUB-01…11 | Create, read, update and deactivate (FR8–FR11); EP/BVA on capacity 0/1/2/199/200/201, 2.5, −1, text and empty; names compared without case; NFR5 concurrency; audit rows (NFR7); the database CHECK constraint |
| `RainFlagTests` | TC-RAIN-01…03 | FR12: who changed the flag and when, audit rows, Admin only |
| `HubUtilizationReportTests` | TC-R2-01…09 | FR50 average of 25.0 minutes; A-13 definitions; date-range boundaries; deactivated hubs; hub filter; CSV totals equal the screen totals (FR51) |
| `SecurityTests` | TC-SEC-01…06 | HTTP 403 for other roles and refusal for anonymous visitors on every UC2 / R2 page; anti-forgery token; controllers never use the database directly |

## Project layout and where your code goes

```
src/SaigonBite.Data       Entities, AppDbContext and migrations: storage only
src/SaigonBite.Business   Services: every business rule
src/SaigonBite.Web        Controllers, views and view models: presentation only
tests/SaigonBite.Tests    xUnit tests
```

Calls only go down: Web → Business → Data. Controllers depend on service interfaces and never on `AppDbContext`, and test TC-SEC-06 checks this.

To add a use case:

1. Add a folder under `SaigonBite.Business`, for example `Orders/` or `Menu/`, with an interface and a service.
2. Register the service in `SaigonBite.Business/DependencyInjection.cs`.
3. Add a controller and views in `SaigonBite.Web`, then enable your item in the side menu in `Views/Shared/_Layout.cshtml`.
4. Use the shared pieces instead of writing your own:
   - `IHubLoadCalculator`: load, badge, `AcceptsNewOrders` (BR8) and `QuietDiscountApplies` (BR7).
   - `ISystemSettingService.GetHeavyRainAsync()`: the rain flag for BR5.
   - `IAuditService.Record(...)`: NFR7.
   - `IClock`: Vietnam time.
   - `PricingPolicy`: the rule numbers.
5. For every new screen text, add its Vietnamese text to `Resources/SharedResource.vi.resx`. The English text is the key.
6. If you change an entity, add a migration:

   ```bash
   dotnet ef migrations add <Name> --project src/SaigonBite.Data --startup-project src/SaigonBite.Web
   ```

## Differences from the Part 2 design

- **USERS:** the table has an extra `UserType` discriminator column (Local / Tourist / Staff). EF Core needs one discriminator per class, and `Role` alone cannot tell the classes apart because three staff roles share `StaffUser`. `Role` and `CustomerType` are kept as in the ERD.
- **AUDIT_LOG:** the table has an extra `Action` column (Create / Update / Deactivate). This lets the audit screen filter by action without reading the JSON values.
- **Demo data:** it is loaded by `DbSeeder` when the app starts, not by a migration. That way it is generated relative to today, and live loads and R2 periods always show data during a demo.
- **Login:** it uses ASP.NET Core cookie authentication with the Identity PBKDF2 password hasher on our own USERS table, not the full ASP.NET Identity tables. This keeps the schema at the 15 tables of the ERD.
