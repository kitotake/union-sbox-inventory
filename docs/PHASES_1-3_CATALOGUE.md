# Phases 1 à 3 : intégration DXRP, registre et scanner

Rien de ce qui suit n'a été compilé ni joué dans s&box ou DXRP.

## Causes trouvées
- Armes absentes de l'inventaire : `DxrpItems.cs` était dans `Dxrp.desactive/`, hors de `Code/`, donc jamais compilé.
- « Poche (0/6) » : indication de touche de DXRP (`HandsEquipment`, `PocketSystem`, `GameConfig.MaxPocketItems`).
  Elle range des objets posés dans le monde (étiquette `pocket_item`), pas l'arme tenue.

## Fonctionnement
- Une arme est soit sur le joueur (DXRP), soit dans l'inventaire (Union), jamais les deux.
- Inventaire ouvert avec une arme rangeable en main : bouton « Mettre dans l'inventaire » (ou commande `union_store`).
- La poche DXRP n'est pas modifiée.

## Fichiers de données (`Data/union-inventory/`)
- `items.json` : registre géré par le scanner. Ajout seul ; l'ancienne version est copiée dans `items.json.bak`.
- `item-overrides.json` : réglages. **Sans `Weight` ni `DefaultWeight`, une arme DXRP reste refusée.**
  Champs pris en charge : `Weight`, `DisplayName`, `CanDrop`, `CanStore`, pour les objets externes (avec préfixe).
  `MaxStack`, `Enabled` et les prix ne sont pas modifiables.
- Commandes hôte : `union_scan`, `union_items_report`. Le scan se lance aussi au démarrage et à l'arrivée du mode de jeu.

## Attention
`TestWithoutCharacter = true` (Bootstrap) : l'inventaire n'est **pas sauvegardé**. Une arme rangée est perdue
à la déconnexion ou au redémarrage. N'utiliser qu'en essai.

## État
| Fonctionnalité | État | Validation |
|---|---|---|
| Armes DXRP dans Union Inventory | Partielle | Substituts ; signatures relevées dans la DLL |
| Objets natifs s&box | Partielle (inchangé) | Substituts |
| Objets des addons | Partielle (API de fournisseur existante) | Substituts |
| Bouton Mettre dans l'inventaire | Partielle : arme tenue seulement | Logique testée ; Razor non compilé |
| Registre JSON | Terminée côté code | Substituts |
| Overrides JSON | Partielle | Substituts |
| Scanner | Partielle : pas de filtre par addon | Substituts |
| Panel administrateur | Non terminée | Aucune |
| Webhooks Discord | Non terminée | Aucune |
| Sauvegardes | Bloquée : aucun personnage lié | Substituts |
| Multijoueur | Non validé | Aucune |
| Redémarrage serveur | Non validé | Aucune |

## Tests (.NET 8, `TestFramework=net8.0`)
Core 80, Game 64, Inventory.Functional 24, DxrpItems 77 : tous passent.
`Dxrp.Tests` ne compile pas (déjà le cas avant ce lot) : il vise l'ancienne passerelle `.csx`.

## Essai en jeu
1. Compiler ; noter toute erreur venant de `Code/Dxrp`.
2. Copier l'exemple d'overrides dans `Data/union-inventory/` (retirer la ligne d'exemple), puis `union_scan`.
3. Se donner une arme, ouvrir avec I, cliquer « Mettre dans l'inventaire », puis la réutiliser ; vérifier les munitions.
4. Recommencer avec un second client non hôte.

## Commande /giveitem
`/giveitem <joueur|me|SteamID> <objet> <quantité>`, dans la discussion, avec la permission DXRP `CommandGiveEquipment`.
L'objet va dans les poches Union (6 cases), en tout ou rien. `union_give` reste disponible pour l'hôte.
Non essayée en jeu.
