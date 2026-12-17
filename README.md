<p align="center">
  <img src="https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet&logoColor=white" alt=".NET">
  <img src="https://img.shields.io/badge/TShock-6.2.1-blue" alt="TShock">
  <img src="https://img.shields.io/badge/version-3.0.0-green" alt="Version">
  <img src="https://img.shields.io/badge/license-MIT-yellow" alt="License">
</p>

Crossplay is a [TShock](https://github.com/Pryaxis/TShock) plugin that lets clients on different Terraria versions join the same server. It rewrites the version of incoming packets so a server running one release accepts players launching any other supported release — closing the gap between mobile, PC and console players on 1.4.4+.

## Features

- **Version spoofing:** Accepts any client from release **269 (1.4.4.0)** up to the latest known builds (including **1.4.6.x**) on a server whose protocol is different, by rewriting the `ConnectRequest` packet to the server's own release.
- **Item filtering:** Hides items a client build does not know about yet (its `maxItemId` is lower than the server's), so older clients never receive unknown item types.
- **Journey mode normalization (optional):** Forces or clears the Journey bit in the client's `PlayerInfo` to match the server's game mode.
- **No version table to maintain:** The target release is read dynamically from `Main.curRelease`, so new Terraria builds work without a plugin update.
- **Safe by design:** The rewrite is only applied when the new packet is byte-for-byte the same length as the original; otherwise the packet is left untouched instead of corrupting the buffer.

## Supported versions

| Role | Versions |
| --- | --- |
| Server | Terraria 1.4.5.8 (`curRelease` 326) with TShock 6.2.1 |
| Clients | 1.4.4.0 – 1.4.4.9 (269–279), 1.4.5.x (315–326), 1.4.6.x (329+) |
| Rejected | Anything older than release 269 (the server boots them as usual) |

Item filtering is applied only when the client's original release is known to the plugin; unknown releases simply join without filtering.

## Installation

1. Drop `Crossplay.dll` into the `ServerPlugins/` folder of your TShock install.
2. Restart the server.
3. The configuration file `tshock/Crossplay.json` is created automatically on first start.

## Configuration

`tshock/Crossplay.json`:

```json
{
  "support_journey_clients": false,
  "debug_mode": false
}
```

| Property | Default | Description |
| --- | --- | --- |
| `support_journey_clients` | `false` | Normalizes the Journey mode bit of the client's `PlayerInfo` to match the server's game mode. |
| `debug_mode` | `false` | Logs every outgoing item packet that is filtered out. |

Reload the configuration at runtime with `/reload`.

## How it works

1. When a client connects, the plugin intercepts the `ConnectRequest` packet (msg 1) before TShock or Terraria read it.
2. The release encoded in the client's version string is parsed; if it is at least 269, the string is rewritten **in place** to the server's own `"Terraria<curRelease>"`, and the original release is stored per player slot.
3. The player receives the usual `Fixing Version...` status message and the handshake continues normally.
4. While the player is online, outgoing item packets (`PlayerSlot`, `ItemDrop`, `UpdateItemDrop`) are checked against the item table for that release: items the client does not know are dropped before they hit the socket.

<details>
<summary>Packet offsets used by the filter (for contributing to the code)</summary>

| Packet | msgId | Item type offset (absolute) |
| --- | --- | --- |
| `PlayerSlot` | 5 | 9 |
| `ItemDrop` | 21 | 25 |
| `UpdateItemDrop` | 90 | 25 |

`ItemDrop` and `UpdateItemDrop` may append shimmer / grab-delay fields **after** the type, so the offset stays valid in both cases.
</details>

## Building from source

```bash
git clone https://github.com/<you>/Crossplay
cd Crossplay
dotnet build -c Release
```

The output is `bin/Release/Crossplay.dll`. Copy it into `ServerPlugins/` and restart the server.

A small integration test client is included in [`tests/fake_client.py`](tests/fake_client.py):

```bash
python3 tests/fake_client.py 7777
```

It connects with a fake `"Terraria329"` client and verifies that the server accepts it, and that a too-old client (`"Terraria200"`) is still rejected.

## Requirements

* TShock 6.2.1+ (.NET 9)

## Bugs & Issues

Bugs or other issues with this plugin should be reported as an issue to this page. Feel free to contact my Discord (@Moneylover3246#9667) for further assistance.

## License

MIT — see [LICENSE](LICENSE).
