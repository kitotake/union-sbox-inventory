# Union s&box Inventory

Inventory module for Union-RP: server-side in-memory API and a separate React demo.

## Integration

- Add-on id: `union_inventory`, target gamemode `unionrp`.
- Framework dependency: `union_framework` API `0.1.x`. Namespace: `UnionFramework.Inventory`.
- Server service id: `inventory`, available through `UnionFramework.Services.Get("inventory")`.

## Install

Copy `lua/addons/union_inventory` next to the framework add-on on the server, with `union_framework` `0.1.x` installed. `ui/` is not needed by the game. This install has not been tried in s&box.

## Server API

Calls return `true`, or `false, errorCode`. `GetSnapshot` returns a table, or `nil, errorCode`.

| Function | Behavior |
| --- | --- |
| `RegisterItem({ id, label, maxStack })` | Registers a definition; duplicates are refused. |
| `Create(ownerId, slotCount)` | Creates an inventory (1 to 200 slots). |
| `Delete(ownerId)` | Deletes an inventory and its content. |
| `AddItem(ownerId, itemId, quantity)` | Adds the whole quantity or nothing. |
| `RemoveItem(ownerId, itemId, quantity, slot?)` | Removes the whole quantity or nothing. |
| `MoveItem(ownerId, fromSlot, toSlot)` | Moves, merges up to `maxStack`, or swaps. Slots start at 1. |
| `GetSnapshot(ownerId)` | Returns a copy `{ slotCount, slots }`; `slots` is sparse, so loop from 1 to `slotCount`. |

```lua
local Inventory = UnionFramework.Services.Get("inventory")
Inventory.RegisterItem({ id = "water", label = "Water", maxStack = 10 })
Inventory.Create("test-owner", 24)
Inventory.AddItem("test-owner", "water", 12)
Inventory.MoveItem("test-owner", 2, 5)
```

Error codes: `invalid_definition`, `item_already_registered`, `invalid_owner`, `invalid_slot_count`, `inventory_already_exists`, `unknown_inventory`, `unknown_item`, `invalid_quantity`, `not_enough_space`, `not_enough_items`, `invalid_slot`, `empty_slot`, `stack_full`.

On reconnection, call `Create` with the same `ownerId`: `inventory_already_exists` means the content is still there. Nothing listens to connect or disconnect events.

## Current limits

- `ownerId` is an opaque string chosen by trusted server code. The Characters module exists but is not integrated yet: never take an owner from a client.
- These functions do no permission check. Future request handlers must derive the owner server-side and validate the request before calling them.
- No persistence, networking, use, drop or transfer between inventories. A reload loses all data.

## React demo

Requires Node.js 20.19+ or 22.12+.

```sh
cd ui
npm install
npm run dev     # open the URL printed by Vite
npm run build   # type check and build
```

The demo uses fictional data and applies moves in the browser. It is **not** connected to the game or the Lua server. `InventorySource` in `ui/src/types.ts` is the interface a future game data source can implement; no React/Lua bridge exists.

## Tests

```sh
lua tests/inventory_test.lua   # from the repository root
```

The framework is stubbed, so this checks the Lua logic only.

## Still to test in s&box

- Module registration and load order (`sh_init.lua` before `sv_init.lua`), with no console error.
- API calls from server code; `tests/inventory_test.lua` is meant to reuse an already loaded module, but running it in game is untested.
- The client cannot reach `sv_init.lua` or its API.
- A real player reconnecting with the same server-derived `ownerId`.
- Server restart and hot reload (data is expected to be lost).
- Framework service visibility and add-on load order in s&box.
