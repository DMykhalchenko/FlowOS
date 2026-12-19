# ADR-0033: The UI/Host Boundary — the UI Moves to a Razor Class Library, the Clients Become Interfaces in `FlowOS.Web.Contracts`, and Contracts May Reference Module Domain/Application but Never Infrastructure

Trace ID: TRC-ADR-0033
Status: Accepted — ratified by the owner in chat on 2026-12-19, as written. The `Platform.Domain` change of point 4 is made in the first layer of the 1.7 series (#11831), the first to reference `Contracts`. It fixes the dependency direction that epics 1 and 3 of the net11 milestone are built on
Related: [`docs/planning/milestone-net11-blazor-hybrid.md`](../planning/milestone-net11-blazor-hybrid.md) §6 row 1.2 (#11826, epic #11822), [`docs/architecture/ui-rcl-inventory.md`](../architecture/ui-rcl-inventory.md) (every number below comes from it), [ADR-0014](0014-web-client-scope-isolation-for-circuit-scoped-dbcontext.md), ADR-0032 (reserved by the plan for first-party authentication, row 3.1), `AGENTS.md` → *Architecture Rules*, `tests/Architecture` ARCH-001 / ARCH-002 / `Web_DoesNotReferenceDomainProjects_Directly`

## Context

The plan puts the UI into a Razor class library (RCL) that a second host, a MAUI Blazor Hybrid shell, loads next to the web host. For that, the RCL may depend only on what the shell can also carry. Today it cannot be said which that is, because the UI reaches data through 212 `I*Client` interfaces **declared in the host project** (`FlowOS.Web`): a library cannot reference the host that references it, so the interfaces must move somewhere both can see before the first component moves.

Measured on `main` (`ddafa879`, 2026-12-17) with `pwsh scripts/tooling/ui-rcl-inventory.ps1`:

- **The UI is injected with 305 distinct types, 2259 times.** 5 framework-neutral types account for 1077 of the injections; 69 UI services declared in Web for 415; 13 platform types (JS runtime, `IPublicOrigin`, options, `UserManager`, …) for 173; 218 data types (`I*Client` plus module and shared-kernel types) for 594.
- **212 `I*Client` interfaces are declared in Web; 196 are injected.** 96 of them name nothing outside Web; 6 name Web and shared-kernel types only; 110 name at least one module type, from 21 modules. No interface names an `*.Infrastructure` type.
- **The module types in those signatures are mostly plain data.** 247 distinct types: 150 records, 54 enums, 5 interfaces, 38 classes (19 of them aggregates or tenant-owned entities, below). The 19 aggregates or tenant-owned entities (`Booking`, `Payment`, `ScheduleSlot`, `Tenant`, `PractitionerProfile`, …) and **22 client interfaces name one**.
- **Eighteen module handlers, repositories and readers are injected straight from `.razor` files** (19 injections: `CreateBookingHandler`, `JoinWaitlistHandler`, `IClientRepository`, …). They skip the client layer, and so skip the scope isolation of ADR-0014.
- **Module Domain and Application projects are clean, with one exception.** Every one references only the shared kernel, its own Domain, and (10 of them) `Microsoft.Extensions.Logging.Abstractions`; ARCH-001/ARCH-002 forbid a reference to any `*Infrastructure*` project. The exception is `FlowOS.Modules.Platform.Domain`, which carries `<FrameworkReference Include="Microsoft.AspNetCore.App" />` for two files, `FlowOSUser : IdentityUser<Guid>` and `FlowOSRole`. A MAUI app has no ASP.NET Core shared framework to reference (stated from the platform's design, not built here). **The plan's premise («Domain/Application have no infrastructure, so the RCL may reference them and the shell carries them») is true for 20 of the 21 modules and not for Platform until that line is changed.** Checked: `FlowOS.Modules.Platform.Domain` builds with `Microsoft.Extensions.Identity.Stores` in its place (build succeeded, 4 warnings); the projects above it were not built.
- **Cost of carrying them.** The 21 module pairs of Domain and Application assemblies are 42 files, 7.4 MB in a Debug build of the host; a Release build with trimming is smaller. That number is the cost of the decision below, not a measured MAUI package size.
- **JavaScript** splits along the same line: 38 of 71 files are loaded by a `<script src>` in the host's document; 32 are imported as modules by the components that use them.

## Options

**A. Contracts holds interfaces and its own DTOs only; no reference to any module.** Every module type named in a signature is re-declared. For the 150 records and 54 enums that is a copy with no new information, maintained twice, with a mapping layer between them on the server side and a second one on the device.

**B. No Contracts assembly; the interfaces go into the RCL.** The shell's HTTP implementations (row 3.3) and the host's server implementations would then reference the whole UI to implement an interface, and the contract tests of 3.3 (the same checks run against both implementations) would drag the UI into a test project that has no use for it.

**C. `FlowOS.Web.Contracts` holds the interfaces and the DTOs that live in Web today, and may reference module `*.Domain` and `*.Application` (never `*.Infrastructure`).** Types that are already data (records, enums, value objects, Application interfaces) stay where they are and are used from the signatures as they are. An aggregate or tenant-owned entity does not appear in a signature; a DTO takes its place.

## Decision (proposed)

Option C.

1. **Four assemblies, one direction.**

   | Assembly | May reference | Must not reference |
   |---|---|---|
   | `FlowOS.Web.Contracts` (new) | shared kernel; module `*.Domain` and `*.Application` | `*.Infrastructure`, `Microsoft.AspNetCore.App`, EF Core, Npgsql, the host, the RCL |
   | `FlowOS.Web.UI` (RCL) | `Contracts`, shared kernel, `Microsoft.AspNetCore.Components.*` | `Microsoft.AspNetCore.Http`, `*.Infrastructure`, EF Core, Npgsql, the host |
   | `FlowOS.Web` (host) | everything, including every `*.Infrastructure` | — |
   | `FlowOS.App` (shell, epic 3) | `FlowOS.Web.UI`, `Contracts`, `FlowOS.Client.Http` | `*.Infrastructure`, the host |

2. **In the RCL:** components, pages, layouts, scoped CSS and `wwwroot/css`, resources, the UI services declared in Web that touch no platform type (the inventory's group a), and the JS files that a component imports as a module. **In the host:** the composition root, endpoints and middleware, `App.razor` (document, CSP, meta), cookies and `HttpContext`, the server implementations of every `I*Client` and the registrations of module Infrastructure, every JS file loaded by a `<script src>`, the service worker.

3. **Contracts may carry module Domain and Application, and may never carry Infrastructure.** The rule is already true of Domain and Application and already tested (ARCH-001, ARCH-002); the new tests (row 1.8) add the same line for Contracts and the RCL. A reference check reads `ProjectReference` strings only, and Contracts reaches every module's Application, so it cannot see points 5 and 6: row 1.8 needs **type-level guards** for them (no `@inject` of a handler, repository or reader in the RCL; no aggregate or tenant-owned type in a client signature), each with a baseline that only shrinks. `Web_DoesNotReferenceDomainProjects_Directly` stays: Domain comes in through Application.

4. **`Platform.Domain` gives up its framework reference** before the first project that references `Contracts` is built for the shell: `Microsoft.AspNetCore.App` → `Microsoft.Extensions.Identity.Stores`. It is a project-file change with no code change. It lands **before** any project references `Contracts` (it is the first commit of the first layer of row 1.9): until then the «must not reference `Microsoft.AspNetCore.App`» cells of point 1 are false, because Contracts → `Platform.Application` → `Platform.Domain` brings it in. The build of Contracts is its proof.

5. **A signature names no aggregate and no tenant-owned entity.** The 22 clients that name one today get a DTO as each is moved (row 1.9); row 1.8 holds the list as a baseline that only shrinks. A record, enum, value object or Application interface in a signature is fine, with two conditions: an Application interface in a signature is a server-side abstraction that the shell must implement or not offer (5 today, listed by the query), and a record that reaches a device obeys the rule that already holds for student-facing read models: no other person's data (`StudentFacingReadModelsCarryNoOtherPersonGuardTests`).

6. **The RCL resolves no module handler, repository or reader from DI.** The 18 types that are injected that way become methods of a client (row 1.9) before the component that uses them moves. The reasons are two: ADR-0014 (a repository in a circuit-scoped component races on the `DbContext`), and a device has no implementation to resolve.

7. **Order.** `Contracts` is created, and an area's client interfaces move into it, **in the PR that moves that area** (row 1.7). The plan's order puts row 1.9 after row 1.7; that cannot hold, because a page that moves to the RCL while its client is still declared in the host makes the RCL reference the host. Row 1.9 keeps its «done» (the web builds and passes CI with no change in behaviour) and runs in lock step with 1.7.

## Consequences

- The shell's HTTP implementations (3.3) and the host's server implementations both implement one interface from one assembly with no UI in it, and the contract tests run against both.
- `Microsoft.Extensions.Logging.Abstractions` is referenced by 10 Application projects only on `net10.0` (`Condition="'$(FlowOsTfm)' == 'net10.0'"`, #11151: the .NET 11 SDK supplies it), so the shell, which targets net11, needs no extra reference.
- Roughly 7 MB (Debug) of module Domain and Application assemblies travel to the device. Their contents are readable there: nothing in Domain or Application may be a secret, which the repository already says of any source file. If the measured package size crosses the threshold row 3.x names, option A for the largest modules is the fallback, and this ADR is amended then.
- 22 client interfaces and 18 injected module types need work that is **not** a move: a DTO, or a client method. That is the real size of row 1.9; the rest of the 212 is a move of a file and a `using`.
- The 96 interfaces that name nothing outside Web move without a change.
- Row 1.8's tests have a baseline to start from: the 22 clients, the 18 types, the one framework reference.

## Limits of the figures

Counts come from a text scan of the repository (the inventory lists its limits): nothing is compiled; a type named in an XML comment inside an interface body is counted as named; an injection through a base class is not seen; the Debug size is not a package size.

## Open questions for the owner

1. **Option C as written?** The alternative that costs the shell less is A for a chosen first slice (the student's), which the plan's row 3.3 already limits itself to; the price is two copies of every data type that slice names. This ADR proposes C because the same types are then one thing on both sides.
2. **The `Platform.Domain` change** (point 4) touches the identity model's project file only; confirm it goes in with the first layer of 1.9 and not earlier.
3. **The 22 aggregate-naming clients.** The proposal replaces each aggregate in a signature with a DTO as the client moves. If the owner would rather keep the aggregate and send it as it is, that is a different ADR: it fixes the domain model's shape as a wire format.
