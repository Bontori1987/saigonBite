# SaigonBite

A cloud-kitchen food ordering and delivery platform built with ASP.NET Core MVC and
Entity Framework Core.

Final project for **Introduction to Software Engineering**, Semester 01 2026–2027.
**Team F1 · Tier 3.**

**Official submission:** tag [`v1.1`](https://github.com/Bontori1987/saigonBite/releases/tag/v1.1) → commit `07fd9bf`.

---

## Overview

SaigonBite is a web platform for a cloud-kitchen operator: several virtual food brands
cook out of shared kitchen hubs, and customers order through a single storefront. The
system covers the whole order lifecycle — browsing menus, building a cart, load-aware
pricing, vouchers, payment, the order state machine, delivery, and two operational
reports.

Two customer types are supported. **Local Customers** register with a phone number;
**Foreign Tourists** register with a passport and email and can save a hotel name and
room number as a delivery address.

Pricing is the heart of the system. The total is calculated in a fixed order — item
subtotal, Quiet Kitchen discount, voucher, delivery fee, free-delivery waiver, rush-hour
surcharge, rain surcharge — with every intermediate value kept unrounded and a single
rounding to the nearest 1,000 VND at the end. Every placed order stores a price snapshot,
so later changes to menu prices, hub load or voucher rules never alter an order that
already exists.

## Tech stack

| Layer | Technology |
|---|---|
| Framework | ASP.NET Core MVC on .NET 10 |
| Data access | Entity Framework Core 10, Code-First with migrations |
| Database | SQL Server (LocalDB in development) |
| UI | Razor Views, Bootstrap 5, custom design system (`site.css`), EN / VI switch |
| Tests | xUnit |

## Team F1

| ID | Member | Git identity | Role | Owns |
|---|---|---|---|---|
| 523C0021 | Hứa Thục Nhi | [`Bontori1987`](https://github.com/Bontori1987) and `Hua Thuc Nhi` | Business Analyst & QA Lead | UC1, UC4, shared pricing and payment engine (BR1–BR14) |
| 523C0007 | Nguyễn Minh Đức | `phuong83033-pixel` | Technical Lead & Scrum Master | UC2, report R2 |
| 523K0043 | Trần Nhật Gia Huy | `NhatGiaHuyT` | Full-Stack Developer & UI/UX Lead | UC3, UC5, UC6, report R1 |

523C0021 appears under two identities because commits made through the GitHub web editor
are attributed to the web account rather than to the git author. They are the same person.

## Use cases

**Main — one per student, each with complete CRUD**

- **UC1 — Place and Manage Orders** (523C0021): cart, checkout, price breakdown, order
  state machine, edit and cancel.
- **UC2 — Manage Hubs and Capacity** (523C0007): kitchen hubs, capacity, live load,
  Quiet / Normal / Full badges.
- **UC3 — Manage Menu and Brands** (523K0043): virtual brands, menu items, availability.

**Supporting**

- **UC4 — Manage Vouchers** (523C0021): PERCENT and FIXED vouchers, caps, validity windows.
- **UC5 — Manage User Accounts** (523K0043): registration for both customer types,
  verification, roles, profiles.
- **UC6 — Deliveries** (523K0043): shipper assignment, delivery and cash-on-delivery
  confirmation.
- **UC7 — Reports**: **R1 Revenue** (523K0043) and **R2 Hub Utilization** (523C0007).

---

## Getting started

### Requirements

- .NET 10 SDK — https://dotnet.microsoft.com/download
- SQL Server LocalDB

Both ship with Visual Studio 2022 or later if you install the **ASP.NET and web
development** workload.

### Run

```bash
git clone https://github.com/Bontori1987/saigonBite.git
cd saigonBite
git checkout v1.1
dotnet run --project src/SaigonBite.Web --launch-profile http
```

Then open **http://localhost:5260**. The `https` profile serves
`https://localhost:7274` instead.

No extra setup is needed. On first start the application applies the EF Core migrations
to `(localdb)\MSSQLLocalDB`, database `SaigonBiteV2`, and — because the Development
environment sets `Seed:Enabled` — loads the demo data. Seeding takes about ten seconds.

To point at a different SQL Server, change `ConnectionStrings:SaigonBite` in
`src/SaigonBite.Web/appsettings.json`.

To start again from clean data:

```bash
dotnet ef database drop -f --project src/SaigonBite.Data --startup-project src/SaigonBite.Web
```

Then run the application again.

### Demo accounts

All demo accounts share the password in `Seed:DemoPassword`
(`src/SaigonBite.Web/appsettings.Development.json`).

| Role | Sign in with |
|---|---|
| System Admin | `admin@saigonbite.test` |
| Second Admin, for the concurrency demo | `admin2@saigonbite.test` |
| Kitchen Staff, Pho Express Hub | `kitchen.phoexpress@saigonbite.test` |
| Shipper | `shipper1@saigonbite.test` … `shipper4@saigonbite.test` |
| Local Customer | `0901234567` |
| Foreign Tourist | `emma.tourist@saigonbite.test` |

### Demo data

`DbSeeder` produces the same data on every run, dated relative to the day it runs:

- 6 brands and 300 menu items.
- 10 hubs. Cho Lon Hub is deactivated, so you can see that deactivated hubs still appear
  in report R2.
- About 1,000 past orders over the previous 30 days, each with a price snapshot, a
  payment and its full status history.
- Live orders for today that put three hubs at fixed loads, so the pricing rules can be
  demonstrated straight away:

  | Hub | Load | Badge | What it shows |
  |---|---|---|---|
  | Pho Express Hub | 20% | Quiet | The 10% Quiet Kitchen discount applies (BR7) |
  | Banh Mi Corner Hub | 62% | Normal | No load discount |
  | Saigon Central Hub | 94% | Full | New orders are refused (BR8); 59 unfinished orders, so deactivation is refused too |

---

## Architecture

Four projects under `src/`, plus the test project. Dependencies point inwards only:
`Web → Business → Domain` and `Web → Data → Domain`.

| Project | Contains |
|---|---|
| `SaigonBite.Domain` | Business rules as pure functions — the pricing engine (BR1–BR14), the order state machine (BR15), the payment strategies. No framework dependencies, so it is testable without a database. |
| `SaigonBite.Data` | EF Core `DbContext`, the 15 entities from the Part 2 ERD, migrations, global query filters for soft delete. |
| `SaigonBite.Business` | Services and orchestration — ordering, hubs, menu, vouchers, reports, seeding, audit. |
| `SaigonBite.Web` | MVC controllers, Razor views, view models, cookie authentication, the EN / VI switch. |
| `tests/SaigonBite.Tests` | xUnit tests, named after the rule each file covers. |

Also in the repository: `db/SaigonBite_schema.sql` (the generated schema) and `docs/`
(known issues and outstanding i18n work).

**Payments use the Strategy pattern.** `IPaymentStrategy` has one implementation per
method, and `PaymentStrategyResolver` selects one at runtime. Adding a payment method
means adding a class and registering it; no existing payment class is touched. See the
Change Request section below.

**Pricing thresholds are configuration, not constants.** The `PricingPolicy` block in
`appsettings.json` holds the Quiet Kitchen threshold and rate, the Full threshold, the
capacity bounds and the heavy-rain surcharge, so a rule change does not need a rebuild.

---

## Tests

```bash
dotnet test
```

313 test cases, all passing. They include 62 Equivalence Partitioning and Boundary Value
Analysis cases covering every numeric threshold in BR1–BR12 and BR14, and 9 tests for
invalid order-state transitions under BR15.

Test files are named after the rule they cover — `Br03_DeliveryFeeTests.cs`,
`Br11_RoundingTests.cs`, `Br15_StateTransitionTests.cs` — so a requirement can be traced
from the Requirements Traceability Matrix in the report straight to the tests that
verify it.

---

## Change Request

No Change Request was issued to the team at the Week 5 checkpoint, so the team applied
the one the specification names as its own example — a sixth payment method, ZaloPay —
as a self-imposed exercise, to measure whether the design really absorbs change locally.

```bash
git diff --stat v1.0 v1.1
git diff --name-status v1.0 v1.1 -- src/SaigonBite.Domain/Payments/
```

The first command reports **7 files changed, 58 insertions, 10 deletions**. The second
returns a single line:

```
A       src/SaigonBite.Domain/Payments/ZaloPayPayment.cs
```

An addition, with no modification beside it: not one of the five existing payment classes
was edited. Tag `v1.0` (commit `21eb5aa`) is the build before the change, and branch
`feat/cr-zalopay` holds the work, merged into `main` with `--no-ff` so the history stays
readable.

---

## Repository conventions

### Branches

- `main` — integrated, releasable. Tagged releases are cut from here.
- `dev` — integration branch.
- `feat/<scope>-<studentid>` — one branch per use case or feature, owned by one student.

Feature branches merge with `--no-ff` so each use case stays visible as a unit in the
history.

### Commits

[Conventional Commits](https://www.conventionalcommits.org/):

```
feat(uc1): add order state machine
fix(uc4): round voucher discount to VND
test(uc1): EP/BVA cases for quantity field
docs: update setup instructions
```

---

## Known limitations

- **FR7** (profile and address editor) and **FR51** (CSV export) are implemented in part.
  Both are marked Partial in the Requirements Traceability Matrix, not Pass.
- **NFR5** (cloud deployment) and **NFR7** (W3C accessibility audit) are Partial.
- End-to-end coverage of the order state machine reaches 4 of 8 valid paths. The
  specification asks for at least 5 invalid-transition tests; 9 are present.
- There is no public cloud deployment. The application runs locally as described above;
  the tagged release and the video demo are the permanent evidence, as section 6 of the
  specification allows.
- Outstanding items are tracked in `docs/known-issues.md`.

---

## Documentation

The consolidated report (Parts 1–3, with the full requirements list, design, test plan,
Requirements Traceability Matrix and Lessons Learnt) and the video demo are submitted
separately through eLearning and Google Drive.

Course project. Not intended for production use.
