import type { ItemStack } from "../types";

export function ItemView({ item }: { item: ItemStack }) {
  return (
    <span className="item">
      <span className="item__label">{item.label}</span>
      <span className="item__quantity">× {item.quantity}</span>
    </span>
  );
}
