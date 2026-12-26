# Union s&box Inventory

Initial scaffold for inventory state, item definitions, and inventory interactions in Union-RP.

## Status

No item, inventory, transfer, or persistence behavior is implemented yet. This repository is only a module boundary and manifest scaffold.

## Integration

- Add-on id: `union_inventory`.
- Target gamemode: `unionrp`.
- Framework dependency: `union_framework` API `0.1.x`.
- Namespace: `UnionFramework.Inventory`.
- The server owns inventory state and validates every move, use, drop, and transfer.
- Keep item definitions separate from client-provided item state.
