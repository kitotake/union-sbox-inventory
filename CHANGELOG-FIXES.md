# Correctifs

## Problèmes corrigés
- Changement de personnage sans déconnexion : `SwitchCharacter` et `UnloadCharacterInventory`. Si la sauvegarde échoue, l'ancien personnage reste chargé.
- Réapparition sur un nouvel objet joueur : l'ancien composant est libéré par la passerelle.
- Achats de sacs : trace écrite avant le débit, référence enregistrée avec la livraison, reprise au chargement, blocage des achats tant qu'un achat n'est pas soldé.
- Configuration de sacs invalide (dont absence de `basic`) : erreur journalisée, modèles par défaut, achats désactivés.
- Objet natif : deux demandes avant la destruction effective pouvaient le ramasser deux fois (défaut identifié à la lecture).
- Achat ou équipement de sac émis avant un changement de personnage : refusé grâce à un numéro de session.
- Rechargement du même personnage : les révisions avancent, le coffre ouvert est fermé.
- Curseur : l'interface fermée ne réécrit plus `Mouse.Visibility` à chaque image.
- `Game.Tests` ne compilait pas (`OnValidate` absent des substituts).
- Chemins `D:\...` et SteamLibrary imposés dans les projets ; projets outils retirés du `.slnx` (s&box peut les régénérer).

## Nouvelles fonctions
`SwitchCharacter`, `UnloadCharacterInventory`, `UnbindCharacter`, `ResolvePendingPurchase`, `RestoreBackpack`, `IInventoryEconomyStatus`, `Container.Rebase`, `BackpackDefinition.Validate`.

## Sécurité
- Les RPC de déplacement, utilisation, dépôt et suppression refusent une révision absente.
- Les révisions croissent d'un personnage à l'autre : une requête ancienne ne s'applique pas au nouveau.
- Requête refusée sur un objet réseau sans propriétaire en session active.
- Ligne de vue exigée à l'ouverture d'un coffre.
- Taille des données d'objet natif vérifiée à la reconstruction.

**Changement de comportement** : un client qui envoyait -1 comme révision est désormais refusé. L'ouverture d'un coffre masqué est refusée.

## Persistance
Espace `purchases/`, champ `LastPurchase`, journaux corrompus horodatés.

## Fichiers modifiés
- `Code/Core` : `Backpack.cs`, `Container.cs`, `InventorySaveData.cs`
- `Code/Game` : `InventoryComponent.cs`, `InventoryComponent.Persistence.cs`, `InventoryComponent.Backpack.cs`, `InventoryPersistence.cs`, `SandboxItems.cs`, `WorldInventoryItem.cs`
- `Code/UI/InventoryPanel.razor`
- `Assets/scripts/UnionInventoryService.csx`
- Les deux `.csproj` s&box, `union_sbox_inventory.slnx`, les trois `.csproj` de test
- `tests/Game.Tests/Program.cs`, `SandboxStubs.cs`
- `README.md`, les trois anciens rapports (mention « historique »)

Créés : `docs/INTEGRATION_ET_API.md`, `docs/SAUVEGARDES.md`, `CHANGELOG-FIXES.md`, `FINAL-AUDIT.md`. Aucun fichier source supprimé.

## Tests exécutés (SDK .NET 8.0.134, `TestFramework=net8.0`)
| Suite | Avant | Après |
| --- | --- | --- |
| Core.Tests | 80 réussis | 80 réussis, 0 échec |
| Game.Tests | ne compilait pas (31 réussis une fois le substitut corrigé) | 60 réussis, 0 échec |
| Inventory.Functional.Tests | 24 réussis | 24 réussis, 0 échec |

Le script DXRP a aussi été compilé contre des substituts temporaires, non livrés : cela ne valide aucune API DXRP. Un test a changé d'attente : quand le disque est totalement en panne, l'achat est maintenant refusé avant le débit.

## Non testé
Compilation s&box, Razor et SCSS, cible .NET 11, multijoueur réel, DXRP.


## Seconde passe
- Réapparition : la correction précédente ne fonctionnait pas. `OnPlayerSpawnedHost` écrasait la référence à l'ancien composant avant `BindCharacter`, et le personnage était refusé comme « déjà chargé ». Il est maintenant transféré sur le nouveau composant ; si la sauvegarde échoue, l'ancien reste référencé.
- Objet natif avec `CanBeDropped` à faux : refusé au ramassage.
- Ajout de `tests/Dxrp.Tests` (5 cas) et d'un cas dans `tests/Game.Tests`.

**Changement de comportement** : après une réapparition, le personnage déjà lié est rechargé sans attendre un nouvel appel à `BindCharacter`.

Fichiers modifiés : `Assets/scripts/UnionInventoryService.csx`, `Code/Game/SandboxItems.cs`, `tests/Game.Tests/Program.cs`, `tests/Game.Tests/SandboxStubs.cs`, `README.md`, `CHANGELOG-FIXES.md`, `FINAL-AUDIT.md`.

Tests (.NET SDK 8.0.134, `TestFramework=net8.0`) : Core 80, Game 61, Functional 24, Dxrp 5, sans échec. Contre des substituts uniquement.

## Objets DXRP et corrections associées

- Sources `dxrp:equipment/` et `dxrp:entity/`, comportements par fournisseur, diagnostic `union_items_report`, compléments `item-overrides.json`.
- Règles DXRP sur les objets rangés : mort, changement de métier, arrestation ; inventaire verrouillé quand le joueur est mort ou entravé.
- `Container.Retype` : toutes les piles sont mises à jour, y compris celles au-delà du nouveau maximum, sans jamais les rogner.
- Chargement : un contenu devenu trop lourd ou une pile trop grande ne rend plus la sauvegarde illisible.
- `CanDrop` et `CanStore` appliqués sur l'hôte ; prix affichés ; quantité sur la barre rapide.
- `tests/Game.Tests/SandboxStubs.cs` : surcharge `Get<T>` en double supprimée.

**Changements de comportement** : sous DXRP, barre Union sur Alt + chiffre ; une sauvegarde en surcharge est acceptée au lieu d'être refusée.

Tests : voir `tests/DxrpItems.Tests`. Détails et limites : `docs/API_ITEMS.md`.

## 31 décembre 2026
- `RequestDelete` refuse un objet dont `CanDrop` est faux (changement de comportement).
- `RequestPickup` refuse une demande émise avant un changement de personnage (paramètre `session`). Un appelant qui ne le transmet pas est refusé.

Tests (.NET SDK 8.0.134, `TestFramework=net8.0`, substituts) : Core 80, Game 64, Functional 24, Dxrp 5, DxrpItems 66, sans échec. Rien n'a été compilé ni essayé dans s&box ou DXRP.
