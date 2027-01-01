# Panel administrateur Union Inventory

## Accès

Le panel est ajouté automatiquement à l'interface locale lorsque le serveur est hébergé par le joueur. Ouvrir ou fermer avec **F7**.

## Fonctions implémentées

- Tableau de bord basé sur `UnionItems.Inspect()` : objets détectés, enregistrés, incompatibles, sans poids, doublons et erreurs.
- Catalogue consultable avec recherche par nom ou identifiant technique.
- Filtre par source : toutes, Union, s&box, DXRP et addons.
- Sélection d'un objet et affichage de son identifiant technique en lecture seule.
- Modification du nom affiché, du poids en grammes, de l'autorisation de dépôt et de stockage.
- Réinitialisation de l'override d'un objet.
- Scan manuel via `ItemAdmin.Scan()`.
- Sauvegarde côté hôte dans `union-inventory/item-overrides.json`, avec copie `.bak` si le fichier existait.
- Historique local des changements dans `union-inventory/admin-history.log`.
- L'identifiant technique source n'est jamais modifié.

## Limites explicites

- L'accès UI est actuellement limité à l'hôte (`Networking.IsHost`). Le projet ne fournit pas encore de pont fiable entre l'identité locale du panneau et les permissions de rang DXRP ; ne pas exposer ce panneau aux autres clients avant cette intégration.
- La gestion joueur visuelle (liste des joueurs, inspection et retrait d'objets) n'est pas implémentée. La commande DXRP existante `/giveitem <joueur> <item> <quantité>` reste disponible, avec ses contrôles de permission existants.
- Les propriétés `Enabled`, `MaxStack` et `Category` ne sont pas exposées car le modèle `ItemOverride` existant ne les prend pas en charge et le catalogue ne possède pas de mécanisme sûr de désactivation administrative.
- Les webhooks Discord ne sont pas ajoutés dans cette livraison.
- La validation réelle en jeu, en réseau et la compilation s&box restent à effectuer.

## Fichiers

- `Code/UI/ItemAdminPanel.razor`
- `Code/UI/ItemAdminPanel.razor.scss`
- `Code/Game/ItemAdmin.cs`
- `Code/Bootstrap/UnionInventoryBootstrap.cs`

## Accès par rang

F7 est ouvert à l'hôte et aux rangs DXRP qui ont la permission `union-inventory.admin`. Le portail préfixe l'identifiant avec celui de l'addon : s'il diffère, écrire l'identifiant complet dans `Data/union-inventory/admin-permission.txt` sur le serveur.
