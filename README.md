[中文](README.zh.md) | **English**

# Furion

**A runtime plugin microkernel for ASP.NET Core.**

Furion provides a plugin system for ASP.NET Core hosts, built around explicit contracts, `.fpkg` packages and a managed lifecycle. It lets capabilities be developed, delivered and operated independently.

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

## Plugins

Furion supports runtime-entry, static-frontend, root-frontend and process plugins. Runtime-entry plugins target `net11.0` and reference `Furion.Abstractions`; every plugin has a `furion-plugin.json` manifest and is packaged as an `.fpkg` file.

Create and run a plugin with the CLI:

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
