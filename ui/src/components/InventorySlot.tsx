import type { ItemStack } from "../types";
import { ItemView } from "./ItemView";

interface Props { number: number; item: ItemStack | null; selected: boolean; onSelect: (slot: number) => void }

export function InventorySlot({ number, item, selected, onSelect }: Props) {
  return (
    <button
      type="button"
      className={selected ? "slot slot--selected" : "slot"}
      aria-pressed={selected}
      aria-label={item ? `Case ${number} : ${item.label}, ${item.quantity}` : `Case ${number} : vide`}
      onClick={() => onSelect(number)}
    >
      {item && <ItemView item={item} />}
    </button>
  );
}
