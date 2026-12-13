# LogiGadget

A small Windows desktop gadget that shows the battery level of your Logitech
devices, read from G HUB. It can also show your Claude plan usage.

## Install

Needs 64-bit Windows and [Logitech G HUB](https://www.logitechg.com/innovation/g-hub.html)
running. You don't need to install .NET.

1. Download `LogiGadget-win-x64.zip` from the repository's **Releases** page.
2. Extract it to a folder you will keep, such as `%LOCALAPPDATA%\Programs\LogiGadget`.
3. Run `LogiGadget.exe`. The exe is not signed, so SmartScreen may warn you:
   choose **More info**, then **Run anyway**.
4. Right-click the gadget and tick **Start with Windows** if you want it at sign-in.

Drag the gadget to move it. Right-click it to refresh or exit.

## Claude usage (optional)

The usage rows appear once Claude Code reports plan limits through the included
status line script. This needs [Node.js](https://nodejs.org). Add this to
`%USERPROFILE%\.claude\settings.json`, with the path to your extracted folder:

```json
{
  "statusLine": {
    "type": "command",
    "command": "node C:/path/to/LogiGadget/claude-statusline.js"
  }
}
```

## Build from source

Needs the .NET 10 SDK.

```powershell
dotnet publish LogiGadget -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
```

## Uninstall

Untick **Start with Windows**, choose **Exit**, then delete the folder and
`%APPDATA%\LogiGadget`. If you set up the status line, remove it from
`settings.json` too.

---

Unofficial; not affiliated with Logitech or Anthropic. G HUB's local interface is
undocumented, so a G HUB update may break the gadget.
