[中文](README.zh.md) | **English**

# Furion

**Everything is a plugin. Effective on install. Zero residue on uninstall.**

Furion is a runtime plugin microkernel for .NET 11 and ASP.NET Core 11. Business capabilities are delivered as independent plugins and managed throughout their lifecycle at runtime.

## Why Furion

Writing code gets faster; shipping it still gets heavier. Once a feature is built, the hard questions remain: how to fit it into a running system, how to replace it at any time, and how to leave the system clean after removal.

Furion treats plugins as first-class runtime citizens and adds the lifecycle layer on top of ASP.NET Core.

- **Everything is a plugin.** Every capability ships as an independent `.fpkg` plugin, ready to be combined by customer, version or scenario.
- **Hot-pluggable.** Install, enable, disable, reload, upgrade and uninstall while the host keeps running.
- **Automatic discovery.** Drop plugins into a configured source or install them through a distribution channel; no manual registration is required.
- **Effective on install.** Activate a plugin and its APIs are ready to call, without republishing the host for every feature.
- **Zero residue on uninstall.** Endpoints, services, event subscriptions, static assets and load contexts are removed with the plugin, leaving the host clean.

## Requirements

.NET 11 SDK and ASP.NET Core 11.

## Installation

```bash
dotnet add package Furion --version 6.0.0
```

## Usage

```csharp
using Furion;

var builder = WebApplication.CreateBuilder(args);
builder.AddFurion();

var app = builder.Build();
app.UseFurion();
app.Run();
```

## Packages

| Package | Used by | Purpose |
| --- | --- | --- |
| `Furion` | Host | Runtime, plugin loading and lifecycle management |
| `Furion.Abstractions` | Plugin authors | Interfaces, models, options, manifest types and error codes |
| `Furion.Hosting` | Host extensions and management plugins | Management, signing, lifecycle and observability contracts |

## Delivery forms

Furion supports four plugin forms, each with its own runtime boundary:

| Form | Runtime behavior |
| --- | --- |
| Runtime entry (`inProcess`) | Runs in the host process with its own dependencies and lifecycle. Supports controllers, minimal APIs, Razor pages, SignalR hubs and background services. |
| Static frontend (`frontend`) | Serves a static site or SPA from the plugin prefix. |
| Root frontend (`mountAt: "root"`) | Mounts a site at the host root. Only one root slot can be active at a time. |
| Process (`process`) | Runs as a child process behind an HTTP reverse proxy for other runtimes or process-level fault boundaries. |

## Quick start

Runtime-entry plugins target `net11.0` and reference `Furion.Abstractions`. Every plugin has a `furion-plugin.json` manifest and is packaged as an `.fpkg` file.

```bash
dotnet tool install -g Furion.Tool --version 6.0.0
dotnet new install Furion.Plugin.Template::6.0.0
furion new Acme.Greeter
cd Acme.Greeter
dotnet run --project Acme.Greeter.DevHost -- --urls http://127.0.0.1:5189
```

Request `http://127.0.0.1:5189/furion/acme-greeter/Plugin/hello`; the response is `hello from acme-greeter`.

## Documentation

- [Documentation](https://next.furion.net/docs)
- [Quick start](https://next.furion.net/docs/getting-started/quickstart)
- [Architecture](https://next.furion.net/docs/core/architecture)
- [CLI reference](https://next.furion.net/docs/reference/cli)
- [Changelog](https://next.furion.net/changelog)

## Contributing

The source code is hosted on [Gitee](https://gitee.com/dotnetchina/Furion). Bug reports and feature requests can be filed through [Gitee Issues](https://gitee.com/dotnetchina/Furion/issues). Pull requests are welcome; keep changes focused and include relevant tests.

## License

Furion is licensed under the [Mozilla Public License 2.0](LICENSE).
