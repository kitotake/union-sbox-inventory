> Document historique. La suite est dans `archives/FINAL-AUDIT.md` et `archives/CHANGELOG-FIXES.md`.

# Inventaire Union RP — audit et intégration

## Périmètre

Le module existant conserve ses 9 mains, 6 places normales et 6 places supplémentaires lorsque le sac est équipé. L’interface et ses menus retirés restent inchangés. Les armes et les vêtements sont hors périmètre. Les permissions et la sécurité réseau n’ont pas été auditées.

## Constats et corrections

| Sujet | Constat | Correction |
| --- | --- | --- |
| Transferts | Les échecs et les fusions partielles ne remontaient pas clairement à l’interface. | Résultat explicite avec quantité demandée et déplacée, messages et sélection conservée après échec. |
| Sélection | Une case pouvait changer entre la sélection et le dépôt. | Révisions des cases source et destination, contrôle avant transfert et annulation de l’action périmée. |
| Main active | Une modification du contenu ne déclenchait pas toujours l’événement. | `HandSelected` est émis à la sélection et lorsque le contenu de la main active change. |
| Molette | Plusieurs systèmes peuvent lire la même entrée. | `HotbarWheelSuppressed` permet au système qui utilise la molette de suspendre la hotbar. Le système appelant doit rétablir la valeur après usage. |
| Définitions | Les identifiants en double et données invalides pouvaient être utilisés. | Catalogue validé, identifiants ambigus exclus et erreurs dans les logs. `ItemDefinition.ValidateCatalog()` recharge le catalogue après modification des ressources. |
| Poids | Les transferts partiels n’exprimaient pas la limite atteinte. | Calcul en grammes, contrôle des deux côtés lors d’un échange et transfert partiel si la pile et son poids le permettent. Limite des mains conservée. |
| Sac | Le modèle pouvait être attaché au premier rendu trouvé. | Référence `CharacterBody` renseignée dans la scène de démonstration, nettoyage à la désactivation/destruction et actualisation si le corps change. Le retrait d’un sac rempli reste refusé. |
| Sol | Le ramassage dépendait du seul stockage normal. | Recherche des places autorisées, vérification de position au dépôt et durée de vie configurable par `DroppedItemLifetimeSeconds`. Une valeur nulle désactive l’expiration. |
| Coffres | Les modifications doivent être partagées entre les vues ouvertes. | Publication des vues après transfert et sauvegarde des changements pour les coffres configurés. La concurrence réelle reste à vérifier avec plusieurs clients. |
| Sauvegarde | Aucun stockage durable n’était intégré au composant. | Fichiers persistants versionnés, deux copies avec contrôle d’intégrité et journal pour les transferts personnage/coffre. Les données invalides ne remplacent pas l’état courant. |

## Mise en service de la sauvegarde

Le système de personnages doit appeler sur l’hôte `LoadCharacterInventory(characterGuid)` après création du composant. Utiliser le GUID durable du **personnage**, pas un identifiant temporaire de connexion. Lors de la création d’un personnage, appeler `LoadCharacterInventory(characterGuid, createIfMissing: true)` pour enregistrer son inventaire initial. Vérifier le `Status` retourné avant d’autoriser le jeu. Une erreur de lecture ne doit pas créer un inventaire de remplacement.

Configurer un `PersistenceKey` GUID stable et unique sur chaque coffre de scène. Un coffre sans clé reste temporaire et écrit un avertissement. Une clé en double ou une sauvegarde illisible bloque le chargement du coffre. Une fois les deux identités configurées, un transfert est journalisé puis rejoué à la prochaine lecture ou écriture en cas d’interruption.

Les fichiers se trouvent dans `FileSystem.Data`, sous `union-inventory/characters` et `union-inventory/chests`. Conserver ce dossier sur le serveur lors des déploiements et prévoir des sauvegardes externes. Le module ne fournit pas de base de données ni de gestionnaire de personnages. Sans liaison du personnage et des coffres, la persistance complète et la reprise conjointe ne sont pas garanties. Les objets au sol ne sont pas persistés.

## Règle de poids soumise à validation

Proposition pour une prochaine modification, sans changement actuel du gameplay.

- Un plafond global configurable pour le poids des mains, des poches et du contenu du sac équipé.
- Le plafond propre au sac reste appliqué en plus du plafond global.
- Déplacer un objet entre les trois zones ne change pas le poids global. Un retrait de coffre ou un ramassage doit respecter les deux limites applicables.

## Fichiers

Fichiers modifiés

- `Code/Core/Container.cs` et `Code/Core/TransferService.cs`
- `Code/Game/InventoryComponent.cs`, `InventoryBackpackVisual.cs`, `ItemDefinition.cs`, `StorageComponent.cs` et `WorldInventoryItem.cs`
- `Code/UI/InventoryPanel.razor`
- `Assets/scenes/minimal.scene`

Fichiers créés

- `Code/Core/ItemCatalog.cs` et `InventorySaveData.cs`
- `Code/Game/InventoryPersistence.cs` et `InventoryComponent.Persistence.cs`
- `tests/Inventory.Functional.Tests` avec le projet, les tests et l’adaptateur de fichiers
- `docs/AUDIT_ET_INTEGRATION.md`

## Vérifications réalisées

- Compilation .NET du module et compilation dans s&box réussies. Le compilateur s&box a zéro erreur pour le module. Le projet d’éditeur du pont contient des avertissements d’API obsolètes préexistants.
- Tests fonctionnels .NET exécutés avec succès, dont fusion partielle, poids, échange, séparation refusée, catalogue, restauration invalide, 20 000 opérations avec contrôle de conservation, lecture depuis un autre processus, reprise du journal et repli sur une copie valide.
- Les tests de reprise sur disque utilisent un adaptateur .NET. Une écriture et une lecture avec `FileSystem.Data` ont aussi réussi dans s&box sur un identifiant temporaire. Le redémarrage réel du serveur reste à vérifier.
- Mesure locale de 200 000 transferts en mode Release après modification, environ 42,5 ms pour 6 cases, 46,7 ms pour 24 et 93,2 ms pour 200. Ces chiffres ne mesurent pas le rendu Razor.
- Dans la session de l’éditeur, la mesure globale indiquait 57,9 images/s sur deux secondes et 0,02 ms de travail UI moyen. Le rendu de l’inventaire n’était pas visible sur la capture, donc aucun résultat visuel de l’interface n’est confirmé.

## À vérifier en jeu

1. Déplacer et échanger entre les 9 mains, les 6 poches et les 6 cases du sac. Tester une pile presque pleine, une quantité refusée et la sélection après échec.
2. Sélectionner la main active, changer son contenu et vérifier l’événement `HandSelected`. Tester la molette avec les autres menus ouverts.
3. Équiper le sac, contrôler son modèle sur le bon personnage, tenter de retirer un sac rempli puis vide et se reconnecter.
4. Déposer près d’un mur, ramasser avec les poches pleines et vérifier l’expiration d’un objet abandonné.
5. Ouvrir un coffre avec deux joueurs et déplacer simultanément la même pile. Vérifier les vues et les quantités finales.
6. Après liaison des GUID, redémarrer le serveur et vérifier mains, poches, sac, main active et coffre. Vérifier aussi les logs en cas de fichier illisible.
