import { createRoot } from "react-dom/client";
import { InventoryWindow } from "./components/InventoryWindow";
import { demoSource } from "./demoSource";
import "./styles/main.scss";

createRoot(document.getElementById("root")!).render(<InventoryWindow source={demoSource} />);
