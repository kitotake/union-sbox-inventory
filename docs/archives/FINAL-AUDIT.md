# Audit après correctifs (30 décembre 2026)

**Verdict : non validé pour la production.** La logique C# est corrigée et testée contre des substituts. Rien n'a été exécuté dans s&box ou DXRP.

## Points du rapport initial

| Point | État | Preuve ou reste à faire |
| --- | --- | --- |
| P1 Distribution DXRP | **Non résolu** | L'assembly n'est toujours pas distribué. Décision et essai sur le portail nécessaires. |
| P1 Changement de personnage | Corrigé | Tests avec substituts. `BindCharacter` doit être appelé par DXRP. |
| P1 Atomicité des achats | Corrigé côté inventaire | Dépend d'une économie durable et idempotente, qui n'existe pas dans le projet. Pannes simulées, pas d'arrêt réel. |
| P1 Dépendances locales | Partiel | Chemins paramétrables, propriétés évaluées avec MSBuild. Compilation s&box sur installation propre non faite. |
| P2 Configuration des sacs | Corrigé | Testé avec substituts. |
| P2 Sauvegarde externe | Non fait | Procédure documentée, aucune automatisation. |
| P2 Objets natifs | Non validé | Essai multijoueur nécessaire. |
| P2 Objets au sol | Limite conservée | Perdus au redémarrage. |
| P2 Concurrence des coffres | Testé en séquence | Deux composants dans un même processus ; pas de vrai réseau. |
| P2 Données persistantes | Partiel | Taille vérifiée pour le natif ; types de composants non filtrés. |
| P2 Interface | Non validé | Razor non compilé ; résolutions non vérifiées ; SCSS inchangé. |
| P2 Documentation | Mise à jour | Anciens rapports marqués historiques. |

## Checklist de mise en production

Aucun des critères suivants n'est validé en conditions réelles : compilation s&box propre, distribution, personnages, achats après arrêt serveur, transferts multijoueurs, coffres, objets natifs, récupération de corruption, interface, régression automatique (pas d'intégration continue), sauvegarde externe, installation DXRP.

## Autres constats
- `Code/Core/InventoryServer.cs` n'est utilisé que par les tests : la couche jeu a sa propre logique. Ses tests ne couvrent pas le jeu.
- `Editor/ClaudeBridge` n'a pas été audité.
- Les anciens prototypes `lua/`, `ui/` et les fichiers `.patch` sont conservés.
- Un journal de transfert qui viserait un fichier dont les deux copies sont corrompues bloquerait les écritures jusqu'à intervention (cas non traité).

## Ordre conseillé
1. Compiler dans s&box et corriger les erreurs éventuelles (Razor, liste blanche).
2. Essayer à deux clients : transferts, coffre, objet natif, changement de personnage.
3. Décider de la distribution DXRP.
4. Brancher l'économie et tester un arrêt réel pendant un achat.


## Seconde passe
Le point « P1 Changement de personnage » ci-dessus était incomplet pour la réapparition : corrigé et couvert par `tests/Dxrp.Tests` (substituts DXRP). Il reste à vérifier dans DXRP que `OnPlayerSpawnedHost` est appelé à chaque réapparition et que l'ancien composant existe encore à ce moment. S'il est déjà détruit, DXRP doit rappeler `BindCharacter`.

Un objet natif non déposable déjà présent dans une sauvegarde ne peut toujours pas être déposé, seulement supprimé.

## Objets DXRP

- La question de la seconde passe a une réponse dans le code DXRP livré avec le projet : la réapparition (`SpawnHost`) réutilise le même objet `Player`. À confirmer en jeu.
- Noms et signatures DXRP utilisés par `Code/Dxrp` contrôlés dans `package.dxura.rp.dll`. Aucune compilation s&box.
- À essayer en jeu : Alt + chiffre face aux touches DXRP, arrestation à distance (position), apparition des entités, icônes, rangement d'arme en multijoueur.
- Restent possibles : objet perdu si le serveur s'arrête entre la sauvegarde du retrait et l'effet ; objets au sol perdus au redémarrage ; une arme rendue à DXRP suit les règles DXRP (mort, déconnexion, arrestation).
