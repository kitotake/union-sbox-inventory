import { useEffect, useState } from "react";
import type { InventorySource, InventoryView } from "../types";
import { InventorySlot } from "./InventorySlot";

export function InventoryWindow({ source }: { source: InventorySource }) {
  const [view, setView] = useState<InventoryView | null>(null);
  const [selected, setSelected] = useState<number | null>(null);

  useEffect(() => { void source.load().then(setView); }, [source]);

  if (!view) return <p>Chargement de l’inventaire…</p>;

  const select = (slot: number) => {
    if (selected === null) {
      if (view.slots[slot - 1]) setSelected(slot);
      return;
    }
    setSelected(null);
    if (slot !== selected) void source.send({ type: "move", fromSlot: selected, toSlot: slot }).then(setView);
  };

  return (
    <main className="window">
      <h1>Sac</h1>
      <p>Démonstration avec des données fictives. Choisissez un objet, puis sa case d’arrivée.</p>
      <div className="window__grid">
        {view.slots.map((item, index) => (
          <InventorySlot key={index} number={index + 1} item={item} selected={selected === index + 1} onSelect={select} />
        ))}
      </div>
    </main>
  );
}
