# Intégration et API

## État DXRP

`Assets/scripts/UnionInventoryService.csx` utilise des types de `Code/`, qui ne sont pas distribués par l'addon (`Contents` vide, seuls `scripts/*` sont des ressources). **En l'état, rien ne prouve que le service compile ou fonctionne dans DXRP.** La stratégie de distribution (publication de l'assembly ou portage en `.csx`) reste à décider et à valider sur le portail DXRP.

## À brancher par le gamemode

| Besoin | API |
| --- | --- |
| Personnage actif ou changement | `UnionInventoryService.BindCharacter(player, guid)` |
| Retour au menu des personnages | `UnionInventoryService.UnbindCharacter(player)` |
| Sans la passerelle | `SwitchCharacter(guid, createIfMissing: true)`, `UnloadCharacterInventory()` |
| Économie | `InventoryComponent.Economy = ...` (`IInventoryEconomy`, idéalement `IInventoryEconomyStatus`) |
| Vendeur de sacs | `InventoryComponent.CanPurchaseBackpack` |
| Mort ou vol | `LoseBackpack()` renvoie les piles ; le gamemode décide de leur sort |
| Restitution | `RestoreBackpack(tierId, piles)` |
| Coffres | `StorageComponent.CanAccess` ou `PublicAccess`, et `PersistenceKey` |

Vérifier chaque résultat. Aucun appel automatique à `BindCharacter` n'existe : sans lui, l'inventaire reste fermé.

## Contrat de l'économie

- `TryCharge` et `Refund` sont idempotents par identifiant d'opération, **y compris après un redémarrage**.
- `Refund` ne fait rien si l'opération n'a pas été débitée.
- `WasCharged` renvoie vrai seulement si l'opération est débitée et non remboursée.

Au chargement d'un personnage, un achat interrompu est livré si `WasCharged` le confirme, sinon remboursé. Tant qu'il n'est pas soldé, les achats sont refusés. `Economy` doit être affecté avant le chargement ; sinon appeler `ResolvePendingPurchase()` ensuite.

## Restitution

`RestoreBackpack` ne peut pas savoir si les piles existent encore ailleurs. Le gamemode doit les retirer du monde et n'honorer chaque perte qu'une fois, sinon des objets sont dupliqués.

## Stockages de véhicules, propriétés, entreprises, factions

Utiliser `StorageComponent` : un GUID stable par stockage dans `PersistenceKey` (renseigné avant l'activation du composant) et la règle d'accès dans `CanAccess`. Deux stockages ne doivent jamais partager un GUID. Non testé avec des stockages créés en cours de partie.

## Requêtes clients

`RequestBuyBackpack` et `RequestBackpackEquipped` exigent `View.Session`. Passer par `BuyBackpack` et `EquipBackpack`, qui le transmettent.

`RequestMove`, `RequestUse`, `RequestDrop` et `RequestDelete` exigent désormais les révisions des cases (valeur supérieure ou égale à 0). Un code client qui envoyait -1 doit transmettre la révision de `View`.
