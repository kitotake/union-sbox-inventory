// DONNÉES DE DÉMONSTRATION : aucun lien avec le jeu ni avec le serveur Lua.
import type { InventorySource, ItemStack } from "./types";

const slots: (ItemStack | null)[] = Array.from({ length: 24 }, () => null);
slots[0] = { itemId: "demo_water", label: "Eau (démo)", quantity: 4, maxStack: 10 };
slots[1] = { itemId: "demo_bread", label: "Pain (démo)", quantity: 2, maxStack: 5 };
slots[5] = { itemId: "demo_water", label: "Eau (démo)", quantity: 8, maxStack: 10 };
slots[8] = { itemId: "demo_radio", label: "Radio (démo)", quantity: 1, maxStack: 1 };

const view = () => ({ slots: slots.map((stack) => (stack ? { ...stack } : null)) });

export const demoSource: InventorySource = {
  load: async () => view(),
  send: async ({ fromSlot, toSlot }) => {
    const from = fromSlot - 1;
    const to = toSlot - 1;
    const source = slots[from];
    const target = slots[to];
    if (!source || from === to) return view();
    if (target && target.itemId === source.itemId) {
      const moved = Math.min(source.quantity, target.maxStack - target.quantity);
      target.quantity += moved;
      source.quantity -= moved;
      if (source.quantity === 0) slots[from] = null;
    } else {
      slots[from] = target;
      slots[to] = source;
    }
    return view();
  },
};
