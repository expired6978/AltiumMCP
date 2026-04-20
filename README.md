# AltiumMCP

MCP server that lets an AI (or any MCP-compatible client) **interact with a live Altium Designer session**. It exposes 148 tools covering schematic, PCB, library, and project operations — the AI reads the design you currently have open, asks questions about it, and can modify it in place while you watch.

This project is a C# rewrite of [eda-agent](https://github.com/salitronic/eda-agent/tree/main) by salitronic. The original Python + DelphiScript bridge has been replaced with a native Altium C# plugin and a .NET CLI client. No Python, no pip, no additional runtime dependencies — just install the plugin and run.

> **Experimental.** Not all tools are extensively tested. Back up any design before using mutation tools.

## How it works

- The **AltiumMcpPlugin** loads directly into Altium Designer as an extension
- When launched, it starts an HTTP MCP server on `localhost:3010`
- The **altium-mcp CLI** (or any MCP-compatible client) connects to that server and calls tools
- Altium executes each command on the UI thread and returns the result
- You see changes happen live in Altium

No file-based IPC, no polling scripts, no scripting engine conflicts.

## Installation

### From a release archive

Download the latest release, extract it, then run the deploy script — it will find your Altium installation automatically and register the extension:

```powershell
.\Deploy.ps1
```

Restart Altium Designer. The plugin will appear under **Extensions**.

To start the MCP server, open any design in Altium with an open Document:

> Menu -> **Altium MCP**

The server starts on `localhost:3010`. Connect to it with `altium-mcp` or any MCP client.

### Building from source

**Requirements:** Visual Studio 2019/2022 (or Build Tools) with MSBuild, .NET 8 SDK.

```powershell
# Build, package into dist\, and deploy in one step:
.\All.ps1

# Or run each step individually:
.\Build.ps1
.\Package.ps1
.\Deploy.ps1

# Debug build:
.\All.ps1 -Configuration Debug

# Self-contained CLI (bundles .NET 8 runtime, ~70 MB):
.\All.ps1 -SelfContained
```

After deployment, restart Altium Designer.

## CLI usage

`altium-mcp` is an interactive REPL that connects to the running plugin.

```
altium-mcp [--host localhost] [--port 3010]
```

Once connected:

```
altium> help                        # list all 148 tools
altium> help pcb                    # filter by name or description
altium> PcbGetNets --help           # show arguments for a specific tool
altium> QueryObjects --object_type eSchComponent --scope active_doc
altium> PcbRunDrc
altium> ProjectGetBom               # waits for result
altium> ProjectExportPdf &          # run in background, returns immediately
altium> tasks                       # list background tasks
altium> task 1                      # view result of task #1
altium> quit
```

Tab completion and live suggestions are available as you type.

## MCP client setup

The plugin speaks standard MCP over HTTP (`http://localhost:3010/mcp`). Connect any MCP-compatible client to it.

### Claude Code

```bash
claude mcp add altium http://localhost:3010/mcp
```

Or to register it at the user level (available across all projects):

```bash
claude mcp add -s user altium http://localhost:3010/mcp
```

Type `/mcp` in a Claude Code session to verify `altium` shows as connected.

### Other MCP clients

Point your client at `http://localhost:3010/mcp`. The server supports standard MCP tool discovery and invocation over HTTP.

## Tools

148 tools across five categories.

### Generic primitives

These cover most day-to-day work and operate on any object type the Altium API exposes.

| Tool | Purpose |
|---|---|
| `QueryObjects` | Read properties from schematic or PCB objects, with filter and scope |
| `ModifyObjects` | Set properties on matching objects |
| `CreateObject` | Create and place a new object |
| `DeleteObjects` | Delete matching objects |
| `BatchModify` | Apply many modify operations in one round trip |
| `GenRunProcess` | Execute any Altium process command with keyed parameters |

**Supported schematic types:** `eNetLabel`, `ePort`, `ePowerObject`, `eSchComponent`, `eWire`, `eBus`, `eBusEntry`, `eParameter`, `ePin`, `eLabel`, `eLine`, `eRectangle`, `eSheetSymbol`, `eSheetEntry`, `eNoERC`, `eJunction`, `eImage`

**Supported PCB types:** `eTrackObject`, `eViaObject`, `ePadObject`, `eComponentObject`, `eArcObject`, `eFillObject`, `eTextObject`, `ePolyObject`, `eRuleObject`

**Scope values:** `active_doc`, `project`, `project:<path>`, `doc:<path>`

### Application (10 tools)

`Ping`, `GetVersion`, `GetOpenDocuments`, `GetActiveDocument`, `SetActiveDocument`, `GetPreferences`, `ExecuteMenu`, `GetClipboardText`, `AppRunProcess`, `StopServer`

### Schematic / Generic (34 tools)

Viewport, selection, ERC, net highlighting, sheet management, placement, and general schematic operations including `PlaceWire`, `PlaceNetLabel`, `PlacePort`, `PlacePowerPort`, `AddSheet`, `RunErc`, `HighlightNet`, `ReplaceComponent`, and more.

### PCB (37 tools)

Net and net class management, design rules, DRC, component placement, track and via operations, polygon management, layer stackup, board outline, and statistics. Key tools: `PcbPlaceTrack`, `PcbPlaceVia`, `PcbRunDrc`, `PcbGetNets`, `PcbMoveComponent`, `PcbGetLayerStackup`, `PcbRepourPolygons`, `PcbGetBoardStatistics`.

### Library (21 tools)

Symbol and footprint creation, pin management, parameter batch editing, library search and comparison. Key tools: `LibCreateSymbol`, `LibAddPin`, `LibCreateFootprint`, `LibGetComponents`, `LibSearch`, `LibDiffLibraries`, `LibBatchSetParams`.

### Project (46 tools)

Full project lifecycle, BOM, netlist, connectivity, compilation, annotations, ECO sync, output generation, variants, and more. Key tools: `ProjectGetBom`, `ProjectGetNets`, `ProjectCompile`, `ProjectAnnotate`, `ProjectExportPdf`, `ProjectExportStep`, `ProjectUpdatePcb`, `ProjectGetVariants`.

## Example prompts

```
"List every component connected to the 3V3 rail and flag anything whose
 datasheet voltage limit is below that."

"Find all net labels that appear only once — those are probably typos."

"Run DRC and summarize violations by severity."

"Every 0402 resistor with value 10k: set Tolerance to 1% and Voltage to 50V."

"What's the total trace length for the USB differential pair, split by layer?"

"Open Resistors.SchLib and report every component missing a Value or Description."
```

## Known limitations

**Back up your designs before using mutation tools.**

- Some Altium API paths behave differently across Altium Designer versions. Queries are generally safer than mutations.
- `ProjectUpdatePcb` wraps the ECO process, which on some Altium builds pops the modal ECO dialog rather than running silently. If components aren't syncing, run **Design -> Import Changes** manually.
- Tools vary in maturity. The generic primitives and core application/project tools are the most tested.

## Build script reference

| Script | Purpose |
|---|---|
| `Build.ps1` | Compile the plugin (MSBuild) and publish the CLI (`dotnet publish`) |
| `Package.ps1` | Copy build outputs into `dist\` ready for deployment |
| `Deploy.ps1` | Copy `dist\` into the Altium extensions folder and register in `ExtensionsRegistry.xml`. **Standalone** - ships with releases. |
| `All.ps1` | Run Build, Package, and Deploy in sequence |

All scripts accept `-SkipPlugin` and `-SkipCli` to operate on only one component. `Build.ps1` and `All.ps1` accept `-Configuration Debug` and `-SelfContained`.
