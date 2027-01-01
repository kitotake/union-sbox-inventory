> Document historique. La suite est dans `archives/FINAL-AUDIT.md` et `archives/CHANGELOG-FIXES.md`.

# Passerelle d'objets et sacs à dos

## Passerelle

| Source | État |
| --- | --- |
| Ressources `.item` Union | Pris en charge, identifiants inchangés. |
| Inventaire natif s&box (prefab avec `BaseInventoryItem`) | Adaptateur `sbox:<chemin du prefab>`, **à tester en jeu**. |
| Addon avec son propre système | Possible en écrivant un `IInventoryItemProvider`, puis `UnionItems.Register(...)`. Aucun addon réel n'a été testé. |
| `BaseAmmoPickup` (munitions natives) | Non pris en charge, signalé dans les logs. |
| Objets natifs sans prefab | Non pris en charge. |

Mise en service des objets natifs : ajouter le composant **Union - Ramassage des objets natifs** sur le joueur, sans autre inventaire natif. Les objets natifs occupent une case chacun, pèsent `SandboxItemProvider.DefaultWeight` (1000 g) et gardent leur état sérialisé, rendu quand on les jette.

Fournisseur externe : Id stables, préfixés automatiquement par `ProviderId`. Appeler `UnionItems.Refresh()` après le montage d'un package.

Si l'extension d'un objet sauvegardé est absente, l'objet est conservé avec ses données, mais il est inutilisable et ne peut pas être jeté.

## Sacs à dos (valeurs provisoires)

| Id | Prix | Cases | Poids max | Perdable |
| --- | --- | --- | --- | --- |
| `basic` | 1 000 | 6 | `BackpackMaxWeight` (15 000 g) | oui |
| `improved` | 8 000 | 12 | 25 000 g | oui |
| `premium` | 30 000 | 24 | 40 000 g | non |

Configurable par `BackpackTiers` sur `InventoryComponent`. Un objet `.item` de sac choisit son modèle avec `BackpackTier`.

Le gamemode doit fournir :

- `InventoryComponent.Economy` (`IInventoryEconomy` : débit et remboursement). Sans lui, tout achat est refusé.
- L'appel à `LoseBackpack()` à la mort ou au vol. La méthode renvoie les piles perdues ; le gamemode décide de leur sort.
- Les règles d'accès à la boutique. `RequestBuyBackpack` ne vérifie ni vendeur ni distance. Aucune interface de boutique n'est fournie.

## Sauvegardes

Format version 2. Les versions 1 sont lues et le sac devient `basic`. **Faire une copie de `FileSystem.Data/union-inventory` avant la mise à jour** : l'ancien code ne lit pas la version 2.

## Fichiers

Créés : `Code/Core/ItemProviders.cs`, `Code/Core/Backpack.cs`, `Code/Game/UnionItems.cs`, `Code/Game/SandboxItems.cs`, `Code/Game/InventoryComponent.Backpack.cs`, `tests/Core.Tests/BridgeTests.cs`, ce rapport.

Modifiés : `Code/Core` (`Container`, `TransferService`, `InventorySaveData`, `PlayerInventory`, `InventoryServer`), `Code/Game` (`InventoryComponent`, `InventoryComponent.Persistence`, `ItemDefinition`, `StorageComponent`, `WorldInventoryItem`), `Code/UI` (changements d'interface précédents et message « Fonds insuffisants »), `tests/Core.Tests/Program.cs`, `README.md`.

Supprimés : aucun fichier.

## Vérifications

- Avant modification : `Core.Tests` 55 réussis, `Inventory.Functional.Tests` 24 réussis.
- Après : `Core.Tests` 70 réussis, `Inventory.Functional.Tests` 24 réussis, aucun échec.
- Les tests ont été lancés en .NET 10 (cible temporairement changée), le projet visant .NET 11.
- `Code/Core` et `Code/Game` compilent contre des **substituts** de l'API s&box. Ce n'est pas une compilation s&box. Le Razor n'a pas été compilé.
- API natives lues dans `Facepunch/sbox-public` (commit 9be4cdaa). Vérifier que la version installée les contient.

## À tester dans s&box

1. Compilation et liste blanche du code.
2. Ramasser puis jeter un objet natif, comparer son état. Les valeurs `[Sync]` sans `[Property]` peuvent être perdues.
3. Multijoueur : ramassage natif depuis un client, achat de sac.
4. Sauvegarde, redémarrage, chargement avec un sac de 24 cases ; affichage de la grille.
5. Jeter un objet depuis le sac et depuis les mains avec la nouvelle zone.

## Limites

- Les armes natives se rangent mais ne s'équipent pas depuis les mains Union.
- Les règles d'ajout propres à un objet natif (`OnAdding`, empilement) ne sont pas exécutées.
- Le système d'objets de DXRP n'a pas été analysé.
- Le sac premium est lié au personnage (GUID), pas au compte. Sans système de personnages, rien n'est lié.

## Décisions à valider

1. Prix, cases et poids.
2. Sac premium lié au personnage ou au compte.
3. Remplacement du premium par un sac perdable : actuellement refusé.
4. Changement de sac : prix plein, sans reprise de l'ancien.
5. Un seul sac par personnage.
6. Poids des objets natifs.
