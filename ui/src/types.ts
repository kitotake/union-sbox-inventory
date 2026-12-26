export interface ItemStack { itemId: string; label: string; quantity: number; maxStack: number }

/** slots[0] correspond à la case 1 côté Lua. */
export interface InventoryView { slots: (ItemStack | null)[] }

/** Une demande, jamais une autorité : ni propriétaire, ni quantité, ni définition. Cases 1-based. */
export type ActionRequest = { type: "move"; fromSlot: number; toSlot: number };

/** À implémenter plus tard par la source de données du jeu. */
export interface InventorySource {
  load(): Promise<InventoryView>;
  send(request: ActionRequest): Promise<InventoryView>;
}
