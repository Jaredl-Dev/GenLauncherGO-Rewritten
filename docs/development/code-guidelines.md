# Code guidelines

## Shared rules

- Each shared rule has one authority, such as `LauncherFileSystemLayout` for executable and folder names,
  `LauncherPaths` for owned paths, `LauncherPreferencesDocumentMapper` for settings persistence, and
  `RemoteLauncherCatalogMapper` for the backend YAML. Reuse or move an authority; never copy its rule.

## Types and abstractions

- Keep types `internal sealed` unless binding, serialization, a framework contract such as an Avalonia control, or an
  actual subclass requires otherwise; the application has no external API consumers.
- Remove superseded code, unused APIs, old names, adapters, and compatibility shims in the same change; leave no
  parallel path without a current caller.
- Do not add speculative extension points or edge cases; require current behavior, an external contract, a reproduced
  defect, or a safety invariant.
- Fixed arguments or localization keys do not justify a type.
- Start with plain data and static functions. Add a class only to own state, a lifetime, an invariant, or an external
  boundary.
- Put new behavior on the type that already owns its data. Do not add a class for each operation, or split one only to
  shorten its constructor.
- Before adding a dependency to a constructor that already takes eight or more, move a decision into a static function
  or a responsibility to its owner. Never bundle dependencies into a holder object.
- Represent each fact once. Pass the original enum or record along; do not restate it as booleans or copy its fields
  into another request.
- Make contradictory results impossible: return `null`, an enum, or a closed set of records, not a success flag beside
  a nullable value.
- Rely on nullable analysis inside the application. Check for null only where reflection, deserialization, or another
  library can bypass it. Keep checks that enforce a real rule, such as a non-empty name or a contained path.
- Some existing code predates these rules. Do not copy it as precedent, and do not refactor it outside the task at
  hand.

| New artifact | Allowed only when |
| --- | --- |
| Interface | It has multiple production implementations, or hides something tests cannot run for real or force to fail: a dialog, another process, the network, elevation, or machine-wide state such as the registry. Temporary-directory file access, pure logic, and mocking convenience do not qualify. |
| Test seam | It is the boundary's only one: an interface, an injected delegate, or an `HttpClient`. |
| Request | It validates a stable operation boundary or is genuinely shared; never just bundle arguments for one internal call. |
| Result | Production callers branch on named outcomes or read structured failure data. Otherwise return `bool`, `null`, or the value itself. |
| Factory | It selects implementations or owns meaningful construction or lifetime policy; never merely call `new`. |
| Coordinator | It owns state, rollback, or lifecycle across several steps; never merely sequence, forward calls, or group dependencies. |
| Mapper or DTO | It crosses an external or persistence boundary. Map once; do not add an intermediate mirror model. |
| Wrapper | It adds an invariant, ownership, or policy. Otherwise call the existing type directly. |

## Side effects and safety

- Never remove, bypass, or weaken a safety or concurrency mechanism without a maintainer's approval; raise it before
  changing it. These include containment, ownership, and reparse-point checks, atomic writes, staging cleanup,
  deployment journaling, rollback and recovery, the hard-link-to-copy fallback, catalog mutation serialization,
  package leases and admission, process-family tracking, and operation snapshots.
- Fail closed when path safety cannot be proven before traversing or mutating owned content.
- Read `LauncherRuntimePathContext.ActivePaths` once, before scheduling work, and keep that snapshot; switching games
  can replace the active paths while the work runs.
- Preserve existing persistence, journal, and recovery file formats, so data and interrupted launches from earlier
  versions still load.
- Never log credentials or tokens, and never write logs that bypass `SensitiveDataRedactingTextFormatter`, which strips
  user paths and secrets.
- Pass `CancellationToken` through asynchronous boundaries.

## Avalonia and localization

- Keep domain decisions, persistence, and launch or update workflows out of code-behind; it handles only focus, layout,
  animation, window chrome, visual-tree mechanics, and event forwarding.
- Respect Avalonia's UI-thread affinity, including for application resources.
- Put user-visible text in `GenLauncherGO/Resources/Strings*.resx`, translated into every locale rather than copied
  from English.

## Comments

- Document external contracts and non-obvious side effects, invariants, compatibility constraints, or platform
  behavior. Do not document obvious implementation details.
