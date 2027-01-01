/// <summary>Feuille de style, identique à celle de la version C# (InventoryPanel et HotbarPanel).</summary>
public static class UixStyles
{
	public const string Sheet = @"
$panel: #1b1e21f5;
$strip: #121416;
$well: #0d0f10;
$steel: rgba(255, 255, 255, 0.12);
$steel-strong: rgba(255, 255, 255, 0.38);
$text: #d9dcdd;
$text-dim: #8b9296;
$signal: #e07a1f;
$alert: #c8453b;
$radius: 2px;

.uix-root {
	position: absolute;
	width: 100%;
	height: 100%;
	justify-content: center;
	align-items: center;
	color: $text;
	font-family: Roboto;
	pointer-events: none;

	.dual-root {
		pointer-events: all;
		position: absolute;
		top: 6%;
		left: 0;
		right: 0;
		bottom: 18%;
		flex-direction: row;
		justify-content: center;
		align-items: center;
		gap: 16px;
		padding: 0 3%;
	}

	/* Quand aucun stockage n'est ouvert → on centre le panneau joueur */
	.dual-solo {
		justify-content: center;
	}

	.dual-solo .left-panel {
		width: 48%;
		max-width: 780px;
	}

	/* Quand un stockage est ouvert → deux panneaux côte à côte */
	.dual-open {
		justify-content: center;
		align-items: flex-start;
	}

	.dual-open .left-panel {
		width: 42%;
		max-width: 720px;
	}

	.dual-open .right-panel {
		width: 38%;
		max-width: 640px;
	}

	.panel {
		flex-direction: column;
		gap: 10px;
		padding-bottom: 12px;
		background-color: $panel;
		border: 1px solid $steel;
		border-radius: $radius;
		box-shadow: 0 10px 30px rgba(0, 0, 0, 0.55);
		overflow: hidden;
		min-width: 0;
		max-height: 100%;
	}

	/* ---------- Barre de titre ---------- */
	.panel-header {
		flex-direction: row;
		align-items: center;
		justify-content: space-between;
		gap: 12px;
		height: 46px;
		padding: 0 8px 0 16px;
		background-color: $strip;
		border-bottom: 1px solid $steel;
		flex-shrink: 0;
	}

	.heading {
		font-size: 21px;
		font-weight: 700;
		color: #eceeee;
	}

	.header-tools {
		flex-direction: row;
		align-items: center;
		gap: 14px;
		flex-shrink: 0;
	}

	/* ---------- Jauge de poids ---------- */
	.weight {
		flex-direction: row;
		align-items: center;
		gap: 10px;
	}

	.weight-text {
		font-size: 15px;
		color: $text-dim;
	}

	.weight-track {
		width: 120px;
		height: 6px;
		background-color: #050606;
		border: 1px solid $steel;
	}

	.weight-fill {
		height: 100%;
		background-color: $signal;
	}

	.weight.full .weight-fill {
		background-color: $alert;
	}

	.weight.full .weight-text {
		color: #e8877f;
	}

	.panel-body {
		flex-direction: column;
		gap: 8px;
		flex-shrink: 1;
		min-height: 0;
		overflow: scroll;
		padding: 0 8px 0 16px;
		scrollbar-width: 6px;
		scrollbar-color: #4a5054 #121416;
		scrollbar-gutter: stable;
	}

	.section-head {
		flex-direction: row;
		align-items: center;
		justify-content: space-between;
		min-height: 20px;
		margin-top: 4px;
		padding-right: 8px;
		flex-shrink: 0;
	}

	.section-label {
		font-size: 14px;
		font-weight: 700;
		color: $text;
	}

	.pack-handle { pointer-events: all; cursor: pointer; }
	.pack-handle:hover { background-color: #2b3135; }
	.section-head .weight-text { font-size: 13px; }
	.section-head .weight-track { width: 80px; height: 5px; }

	.grid {
		flex-direction: row;
		flex-wrap: wrap;
		gap: 5px;
		width: 100%;
		flex-shrink: 0;
	}

	/* ---------- Cases : creusées dans le panneau ---------- */
	.slot {
		position: relative;
		width: 15.2%;
		height: 92px;
		flex-shrink: 0;
		justify-content: center;
		align-items: center;
		background-color: $well;
		border: 1px solid rgba(255, 255, 255, 0.07);
		border-top: 1px solid #000000;
		border-bottom: 1px solid rgba(255, 255, 255, 0.16);
		border-radius: $radius;
		box-shadow: inset 0 4px 9px rgba(0, 0, 0, 0.75);
		cursor: pointer;
	}

	/* Les 9 mains tiennent sur une ligne, dans le même ordre que la hotbar. */
	.hands .slot {
		width: 9.9%;
		height: 78px;
	}

	.hands .slot-name { display: none; }

	.slot:hover {
		background-color: #15181a;
		border-color: rgba(255, 255, 255, 0.24);
	}

	.slot.selected {
		background-color: #1f2326;
		border: 1px solid $signal;
	}

	/* Repère de la case active */
	.slot.active-hand::after {
		content: """";
		position: absolute;
		top: 0;
		right: 0;
		width: 16px;
		height: 3px;
		background-color: $signal;
	}

	.slot.active-hand .slot-key {
		color: #ffffff;
	}

	.slot-key, .slot-quantity {
		position: absolute;
		font-weight: 700;
	}

	.slot-key {
		top: 4px;
		left: 7px;
		font-size: 15px;
		color: #6f777b;
	}

	.slot-quantity {
		bottom: 4px;
		right: 7px;
		font-size: 15px;
		color: $text;
	}

	.slot-name {
		position: absolute;
		left: 7px;
		bottom: 5px;
		max-width: 68%;
		overflow: hidden;
		white-space: nowrap;
		text-overflow: ellipsis;
		font-size: 12px;
		color: $text-dim;
	}

	.item-image {
		width: 84%;
		height: 66%;
		margin-bottom: 10px;
		background-size: contain;
		background-position: center;
		background-repeat: no-repeat;
	}

	.item-fallback {
		font-size: 14px;
		color: $text;
	}

	/* ---------- Détail de l'objet ---------- */
	.details {
		flex-direction: column;
		align-items: flex-start;
		gap: 2px;
		min-height: 28px;
		margin: 0 16px;
		flex-shrink: 0;
	}

	.item-name {
		font-size: 17px;
		font-weight: 700;
		color: #eceeee;
	}

	.muted {
		font-size: 12px;
		color: $text-dim;
	}

	.notice {
		font-size: 13px;
		color: $text;
	}

	.item-details {
		min-height: 74px;
		padding-top: 8px;
		border-top: 1px solid $steel;
	}

	/* ---------- Boutons ---------- */
	.actions {
		flex-direction: row;
		gap: 5px;
		padding: 0 16px;
		flex-shrink: 0;
	}

	.uix-button {
		padding: 6px 10px;
		justify-content: center;
		align-items: center;
		background-color: #272b2e;
		border: 1px solid $steel;
		border-radius: $radius;
		color: $text;
		font-size: 13px;
		font-weight: 700;
		text-transform: uppercase;
		letter-spacing: 1px;
		cursor: pointer;
	}

	.uix-button:hover {
		background-color: #343a3e;
		border-color: rgba(255, 255, 255, 0.28);
	}

	.uix-button:active {
		background-color: $strip;
	}

	.header-button {
		width: 30px;
		height: 30px;
		padding: 0;
		font-size: 20px;
		letter-spacing: 0;
		background-color: transparent;
		border-color: transparent;
	}

	.action {
		flex-grow: 1;
		height: 32px;
		padding: 0 6px;
	}

	.disabled {
		opacity: 0.35;
	}

	.small-button {
		font-size: 12px;
		flex-shrink: 0;
		margin-top: 4px;
		padding: 4px 10px;
	}

	/* ---------- Séparer une pile ---------- */
	.dialog {
		pointer-events: all;
		position: absolute;
		top: 32%;
		left: 50%;
		transform: translateX(-50%);
		width: 320px;
		padding: 14px 16px 16px;
		gap: 12px;
		flex-direction: column;
		background-color: #1b1e21;
		border: 1px solid $steel;
		border-radius: $radius;
		box-shadow: 0 12px 36px rgba(0, 0, 0, 0.7);
		z-index: 20;
	}

	.split-controls {
		flex-direction: row;
		align-items: center;
		justify-content: center;
		gap: 8px;
	}

	.split-count {
		min-width: 56px;
		padding: 3px 0;
		justify-content: center;
		text-align: center;
		background-color: $well;
		border: 1px solid $steel;
		font-size: 20px;
		font-weight: 700;
	}

	.hint {
		position: absolute;
		bottom: 24px;
		left: 24px;
		padding: 6px 10px;
		background-color: rgba(18, 20, 22, 0.75);
		border: 1px solid $steel;
		border-radius: $radius;
		font-size: 13px;
		color: $text-dim;
		pointer-events: none;
	}

	scrollbar {
		background-color: $strip;
		width: 6px;
	}

	scrollbar .thumb {
		background-color: #4a5054;
		border-radius: 0;
	}
}

/* ========== INFOBULLE ========== */
.item-tooltip {
	position: absolute;
	flex-direction: column;
	gap: 2px;
	width: 250px;
	padding: 10px 12px;
	background-color: #121416f7;
	border: 1px solid rgba(255, 255, 255, 0.2);
	border-radius: $radius;
	box-shadow: 0 8px 20px rgba(0, 0, 0, 0.6);
	pointer-events: none;
	z-index: 1000;
}

.tooltip-name {
	font-size: 16px;
	font-weight: 700;
	color: #eceeee;
}

.tooltip-category {
	font-size: 12px;
	color: $text-dim;
}

.tooltip-text {
	margin: 6px 0;
	font-size: 13px;
	line-height: 18px;
	color: $text;
}

.tooltip-row {
	flex-direction: row;
	justify-content: space-between;
	margin-top: 3px;
	font-size: 13px;
}

.tooltip-key { color: $text-dim; }
.tooltip-value { font-weight: 700; color: $text; }

/* ========== OBJET TIRÉ À LA SOURIS ========== */
.drag-ghost {
	position: absolute;
	width: 76px;
	height: 76px;
	justify-content: center;
	align-items: center;
	transform: translate(-50%, -50%);
	background-color: rgba(18, 20, 22, 0.72);
	border: 1px solid $steel-strong;
	border-radius: $radius;
	pointer-events: none;
	z-index: 900;
}

.ghost-image {
	width: 76%;
	height: 76%;
	background-size: contain;
	background-position: center;
	background-repeat: no-repeat;
}

.ghost-name { font-size: 12px; color: $text; }

.ghost-quantity {
	position: absolute;
	right: 5px;
	bottom: 3px;
	font-size: 13px;
	font-weight: 700;
	color: $text;
}

/* ========== DROP ZONE (jet au sol) ========== */
.drop-zone {
	position: absolute;
	left: 50%;
	bottom: 112px;          /* juste au-dessus de la hotbar */
	transform: translateX(-50%);
	width: 62%;
	max-width: 780px;
	height: 46px;
	flex-direction: row;
	align-items: center;
	justify-content: center;
	gap: 12px;
	background-color: rgba(13, 15, 16, 0.8);
	border: 1px solid rgba(255, 255, 255, 0.24);
	border-radius: $radius;
	opacity: 0;
	pointer-events: none;
	transition: opacity 0.2s;
	z-index: 15;
}

.drop-zone.is-visible {
	opacity: 1;
	pointer-events: all;
}

.drop-zone:hover {
	background-color: rgba(39, 43, 46, 0.95);
	border-color: $steel-strong;
}

.drop-text {
	font-size: 16px;
	font-weight: 700;
	color: $text;
}

.uix-bar {
	position: absolute;
	left: 0;
	bottom: 14px;
	width: 100%;
	height: 78px;
	justify-content: center;
	align-items: flex-end;
	font-family: Roboto;
	pointer-events: none;

	.hotbar {
		flex-direction: row;
		align-items: flex-end;
		justify-content: center;
		gap: 4px;
		opacity: 0;
		pointer-events: none;
		transition: opacity 0.25s;
	}
	.hotbar.is-visible { opacity: 1; }
	.hotbar.interactive { pointer-events: all; }
	.hotbar-slot {
		position: relative;
		flex-direction: column;
		align-items: center;
		justify-content: center;
		flex-shrink: 0;
		width: 64px;
		height: 56px;
		padding: 5px 6px 12px;
		background-color: rgba(13, 15, 16, 0.45);
		border: 1px solid rgba(255, 255, 255, 0.08);
		border-radius: 2px;
		transition: width 0.15s, height 0.15s;
	}
	.hotbar-slot.is-active {
		width: 88px;
		height: 72px;
		padding-bottom: 4px;
		background-color: rgba(13, 15, 16, 0.72);
		border-color: rgba(255, 255, 255, 0.3);
	}
	/* Même repère que dans la grille */
	.hotbar-slot.is-active::after {
		content: """";
		position: absolute;
		top: 0;
		right: 0;
		width: 16px;
		height: 3px;
		background-color: #e07a1f;
	}
	.hotbar-key {
		position: absolute;
		left: 5px;
		top: 2px;
		font-size: 12px;
		font-weight: 700;
		color: rgba(255, 255, 255, 0.5);
	}
	.hotbar-quantity {
		position: absolute;
		bottom: 2px;
		right: 5px;
		font-size: 12px;
		font-weight: 700;
		color: rgba(255, 255, 255, 0.8);
	}
	/* Le nom occupe le bas de la case active : la quantité passe en haut, sous le repère. */
	.hotbar-slot.is-active .hotbar-quantity { bottom: auto; top: 5px; }
	.hotbar-image {
		width: 100%;
		height: 100%;
		background-size: contain;
		background-position: center;
		background-repeat: no-repeat;
	}
	.hotbar-name {
		font-size: 13px;
		color: #eceeee;
		max-width: 100%;
		white-space: nowrap;
		overflow: hidden;
	}
	.hotbar-fallback { font-size: 12px; color: #d9dcdd; overflow: hidden; }
}

.pack-section { flex-direction: column; flex-shrink: 0; }
.uix-root .uix-button { text-align: center; justify-content: center; }
/* Au-dessus du bandeau de vie de DXRP. */
.uix-root .hint { bottom: 112px; left: 10px; }
/* ========== PANEL F7 ========== */
.uix-admin { position: absolute; top: 15%; left: 25%; width: 50%; height: 60%; display: none; flex-direction: column; background-color: #1b1e21f5; border: 1px solid rgba(255, 255, 255, 0.12); border-radius: 2px; box-shadow: 0 10px 30px rgba(0, 0, 0, 0.55); z-index: 30; }
.uix-admin.open { display: flex; pointer-events: all; }
.uix-buttons { flex-direction: row; gap: 5px; flex-shrink: 0; }
.uix-admin .panel-header { flex-direction: column; align-items: flex-start; height: auto; padding: 10px 16px; gap: 8px; flex-shrink: 0; }
.uix-admin .uix-button { white-space: nowrap; flex-shrink: 0; }
.uix-rows { flex-direction: column; flex-grow: 1; overflow-y: scroll; padding: 8px 16px; }
.uix-row { flex-direction: row; align-items: center; padding: 6px 0; font-size: 14px; border-bottom: 1px solid rgba(255, 255, 255, 0.08); flex-shrink: 0; }
.uix-row .cell { width: 20%; }
.uix-give { flex-direction: row; flex-wrap: wrap; align-items: center; gap: 5px; padding: 8px 0; flex-shrink: 0; }
.hidden, .uix-root .hidden { display: none; }
.uix-row .wide { width: 36%; }
.uix-row .uix-button { width: 120px; margin-right: 6px; }
/* ========== VENDEUR ========== */
.offer {
	flex-direction: row;
	align-items: center;
	gap: 12px;
	padding: 6px 12px 6px 6px;
	flex-shrink: 0;
	background-color: #0d0f10;
	border: 1px solid rgba(255, 255, 255, 0.07);
	border-radius: 2px;
	cursor: pointer;
}
.offer:hover { background-color: #15181a; border-color: rgba(255, 255, 255, 0.24); }
.uix-root .offer.selected { background-color: #1f2326; border: 1px solid #e07a1f; }
.offer-picture { width: 48px; height: 48px; flex-shrink: 0; }
.offer-image { width: 100%; height: 100%; background-size: contain; background-position: center; background-repeat: no-repeat; }
.offer-text { flex-direction: column; flex-grow: 1; flex-shrink: 1; min-width: 0; }
.offer-name { font-size: 15px; font-weight: 700; color: #eceeee; }
.offer-price { font-size: 16px; font-weight: 700; color: #eceeee; flex-shrink: 0; }
.order {
	flex-direction: row;
	align-items: center;
	gap: 8px;
	margin: 0 16px;
	padding-top: 10px;
	border-top: 1px solid rgba(255, 255, 255, 0.12);
	flex-shrink: 0;
	.item-name { flex-grow: 1; }
	.offer-price { min-width: 90px; justify-content: flex-end; text-align: right; }
	.step { width: 30px; height: 30px; padding: 0; font-size: 18px; letter-spacing: 0; }
}
.uix-row .price-entry {
	width: 100px;
	height: 28px;
	margin-right: 6px;
	padding: 4px 8px;
	background-color: #0d0f10;
	border: 1px solid rgba(255, 255, 255, 0.16);
	border-radius: 2px;
	font-size: 14px;
	color: #d9dcdd;
	cursor: text;
}
.uix-row .price-entry:focus { border-color: #e07a1f; }
.uix-row .price-button { width: 84px; }
.uix-row .keep-button { width: 230px; }
.uix-root .offer .rarity-0 { color: #eceeee; }
.uix-root .offer .rarity-1 { color: #5fc46b; }
.uix-root .offer .rarity-2 { color: #4f9dea; }
.uix-root .offer .rarity-3 { color: #b36fe0; }
.uix-root .offer .rarity-4 { color: #f0a03c; }

.uix-row .chest-name { width: 34%; flex-shrink: 1; }
.uix-root .uix-give .chosen { border: 1px solid #e07a1f; background-color: #343a3e; }
/* ========== RARETÉ ET LÉGALITÉ ========== */
.tooltip-rarity { font-size: 12px; font-weight: 700; }
.item-tooltip .rarity-0, .uix-root .uix-row .rarity-0 { color: #b9bdc1; }
.item-tooltip .rarity-1, .uix-root .uix-row .rarity-1 { color: #5fc46b; }
.item-tooltip .rarity-2, .uix-root .uix-row .rarity-2 { color: #4f9dea; }
.item-tooltip .rarity-3, .uix-root .uix-row .rarity-3 { color: #b36fe0; }
.item-tooltip .rarity-4, .uix-root .uix-row .rarity-4 { color: #f0a03c; }
.item-tooltip .legal .tooltip-value, .uix-root .uix-row .legal { color: #7fc98a; }
.item-tooltip .illegal .tooltip-value, .uix-root .uix-row .illegal { color: #e0604f; }
";
}
