> Document historique. La suite est dans `archives/FINAL-AUDIT.md` et `archives/CHANGELOG-FIXES.md`.

# Correctifs d'audit : phases A et B

## À faire côté gamemode (changements de comportement)

- Appeler `LoadCharacterInventory(guid, createIfMissing: true)` et vérifier son résultat. Avant cela, le joueur ne peut rien faire (`RequireCharacter`, activé par défaut). Désactivé uniquement dans `minimal.scene` pour les essais.
- Coffres : fournir `StorageComponent.CanAccess`, ou cocher `PublicAccess`. Sans l'un des deux, accès refusé.
- Coffres : un `PersistenceKey` valide est obligatoire pour qu'un personnage chargé puisse y prendre ou déposer des objets.
- Achats : fournir `InventoryComponent.Economy` et `InventoryComponent.CanPurchaseBackpack` (vendeur à proximité).
- `IInventoryEconomy.TryCharge` et `Refund` reçoivent un identifiant d'opération et doivent être idempotents.

## Corrigé

- Toute modification est annulée si la sauvegarde échoue ; les objets du monde ne sont détruits ou créés qu'après.
- Achat refusé sans personnage chargé.
- Journal de transfert : une fois écrit, l'opération est validée (l'annuler provoquait une duplication au rejeu) ; un journal tronqué est mis de côté au lieu de bloquer toutes les sauvegardes.
- `OnStart` n'ajoute plus le kit de départ par-dessus un personnage déjà chargé.
- Un même personnage ne peut plus être chargé sur deux joueurs.
- Ramassage natif : limite de fréquence, `CanPickupWorldItem`, ligne de vue.

## Constat d'audit non retenu : restauration des prefabs

`GameObject.Serialize()` renvoie bien un patch pour une instance de prefab, mais `Deserialize` recharge le prefab
et applique ce patch, et `SceneUtility.MakeIdGuidsUnique` remappe sa table d'identifiants
(Facepunch/sbox-public, commit 9be4cdaa). La restauration n'a donc pas été réécrite. À confirmer en jeu.

## Non vérifié

- Compilation s&box et Razor. `tests/Game.Tests` compile le code du jeu contre des substituts.
- Multijoueur réel, prefabs natifs modifiés, ligne de vue avec la vraie physique, activation des objets préparés désactivés.

## Limites restantes

- Un arrêt du serveur entre le débit et la sauvegarde d'un achat peut laisser un débit sans sac. Il faut un journal d'achats côté économie.
- Phase C non traitée : validation de `BackpackTiers` et des fournisseurs, poids global, chemin `D:\...` du `.csproj`.
