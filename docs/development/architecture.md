# Architecture

The solution uses one application project, one test project, and test-only analyzer tooling, with no `src` folder:

| Project | Responsibility |
| --- | --- |
| `GenLauncherGO` | Windows Avalonia application with feature-local rules, side effects, workflows, and presentation |
| `GenLauncherGO.Tests` | Observable behavior, compatibility, recovery, and file-system safety tests |
| `eng/GenLauncherGO.TestAnalyzers` | Test-only analyzer enforcing the repository's test-method naming convention |

The build enforces the project-reference graph: the application and analyzer reference no projects, and tests
reference the analyzer only as analyzer tooling.

## Features

The application entry point ([`Program.cs`](../../GenLauncherGO/Program.cs)) and Avalonia application class
([`App.axaml`](../../GenLauncherGO/App.axaml) / [`App.axaml.cs`](../../GenLauncherGO/App.axaml.cs)) live at the
`GenLauncherGO` project root.

Production code is feature-first. Each feature under `GenLauncherGO/Features` keeps its rules, side-effect
implementations, and presentation together, with purposeful `Views` (holding `.axaml`, `.axaml.cs`, and view-only
controls, while ViewModels stay with their feature or sub-capability) and resource directories. When a feature owns
distinct internal workflows, organize them into domain sub-capability folders (such as `Integrity/Resolution`,
`Launching/Deployment`, `Mods/Remote`, `Mods/Images`, `Mods/Import`, `Mods/Packages`, `Settings/Installations`,
`Settings/Executables`, `Updating/AppUpdate`, and `Updating/S3`), keeping each sub-capability's interfaces,
implementations, and data types together. Do not add technical layer folders such as `Contracts`, `Models`, `Services`,
or `Support`, or any folder solely for file count, symmetry, or anticipated growth. `GenLauncherGO/Shared` holds
cross-feature code, including app-wide dialogs and file pickers (`Shared/Dialogs`, with `Shared/Dialogs/Views`) and core
runtime primitives (`Shared/Runtime`).

| Feature | Owns |
| --- | --- |
| `Startup` | Host composition, startup workflow, choosing the game at startup, and shutdown |
| `Settings` | Preferences and their persistence mapping, game discovery and setup (`Installations`), executable discovery and selection (`Executables`), and the settings screens |
| `Mods` | Content identities, catalogs, remote YAML binding (`Remote`), reconciliation, manual import (`Import`), package activity, folders, and installation (`Packages`), images/themes (`Images`), and mod presentation |
| `Launching` | Arguments, launch coordination, process tracking, and deployment/recovery (`Deployment`) |
| `Integrity` | Scanning, snapshots, targets, launch-time resolution (`Resolution`), and review |
| `Updating` | Package updates, S3 sync/repair (`S3`), and the launcher's own update service (`AppUpdate`) |
| `Launcher` | The main window, its lists, the launcher dialogs, and coordination across user workflows, including self-update and restart |

## Dependencies and state

- A feature may depend only on features to its left: `Settings`, `Mods`, `Updating`, `Integrity`, `Launching`,
  `Launcher`, `Startup`. A type that several features need belongs to the leftmost one that uses it, or to `Shared` when
  it is not specific to any feature. Do not add to the links that already break this order.
- `Shared` depends on no feature, except `LauncherYamlContext`, which must list every YAML document.
- Each mutable model has one owner that changes and saves it. Other code asks the owner, and view models keep only
  display state.
- Separate deciding from doing. Compute decisions in functions over plain data, such as
  `LauncherInstallations.ResolvePreferredGame`, and leave file, process, network, and dialog calls to a thin layer
  around them.

## Composition and paths

`LauncherApplicationHost.CreateServiceCollection` owns runtime composition. Bootstrap has a separate provider so it can
validate storage before runtime file logging starts.

Mutable paths carry their owning root so file operations can reject traversal and reparse-point escapes.

## Backend compatibility

GenLauncherGO consumes an external backend tied to [p0ls3r](https://github.com/p0ls3r) and the original GenLauncher
project. This repository does not control that backend, so its legacy remote YAML names and structure are preserved
exactly in the `Features/Mods/Remote` transport documents and mapped once into normalized application concepts. Do not
rename or reshape that manifest contract without a deliberate compatibility plan coordinated with the backend
maintainers.
