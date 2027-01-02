# Reprise du prototype .csx (testé en local, pas encore validé avec des joueurs distants)

Décision de l'utilisateur : port progressif du C# vers des scripts `.csx`, prototype d'abord, validation sur
serveur dédié, puis port complet (conteneurs, sacs, coffres, objets au sol, catégories, gestion des joueurs,
administration F7, webhooks Discord). Raison : un addon publié ne livre que les ressources et les `.csx`, pas `Code/`.

Règles données par l'utilisateur : ne jamais modifier la version C# de référence ; ne supprimer aucun fichier sans
lui demander ; n'inventer aucune API DXRP (vérifier dans package.dxura.rp.dll) ; une compilation n'est pas un test en
jeu ; webhooks : adresse uniquement côté serveur, jamais synchronisée, ni dans les logs, ni dans git.

## Fichiers
- `Assets/scripts/uix_model.csx` données, zones (Mains 9, Poches 6, Sac 6 / 12 / 24) et catalogue (objets de
  `Assets/items/*.item`, trois sacs, trois objets de la banque) ; `uix_store.csx` sauvegarde version 2 (2 copies + somme de contrôle, dossier Data
  `union-inventory-csx/`, séparé de la version C# ; convertit la version 1) ; `uix_game.csx` liaison DXRP ; `uix_host.csx`
  règles serveur ; `uix_world.csx` objet et sac au sol, vendeur, coffre ; `uix_chests.csx` liste, accès et contenus des coffres ; `uix_wear.csx` sac visible sur le dos ; `uix_bags.csx` sacs et objets au sol ; `uix_service.csx` composant [AddonService], RPC, touches et molette ;
  `uix_ui.csx` barre, inventaire, panel F7 ; `uix_style.csx` styles repris des `.scss` de la version C#.
- `Assets/icons/` : copie des icônes de la version C#.
- `tests/scripts/uix_tests.csx` : 94 tests des règles avec un faux jeu.
- `tests/banc/` : lance les scripts avec le vrai Breen et le vrai package.dxura.rp.dll, sans moteur natif.

## Touches
I inventaire ; 1-9 et molette : case de main ; K range l'arme tenue ; F7 panel (permission `admin`), qui permet aussi de donner
un objet. Alt + chiffre reste à DXRP. Poids : 20 kg mains + poches, plus la limite du sac. Une arme pèse 1000 g par défaut, modifiable dans
`union-inventory-csx/item-weights.json` (`{"Default":1000,"Items":{"id":3000}}`).

## Sacs, mort, rareté (règles données par l'utilisateur le 1er janvier 2027)
- Trois sacs, valeurs de `Code/Core/Backpack.cs` : base 6 places / 15 kg, amélioré 12 / 25 kg, premium 24 / 40 kg. Changer de sac
  garde le contenu et rend l'ancien.
- À la mort : le sac porté tombe toujours avec son contenu, **premium compris** (la version C# le protège). L'arme tenue tombe selon
  `DropWeaponOnDeathChance` de DXRP (50 par défaut), réglage que DXRP applique déjà à ses propres armes. Mains et poches sont gardées.
- Le sac au sol se fouille (touche Utiliser) : prendre, déposer, ou « Prendre le sac » si on n'en porte pas. Il disparaît après 10 minutes
  et ne survit pas à un redémarrage. Son contenu n'est envoyé qu'à celui qui fouille.
- Rareté (Commun, Peu commun, Rare, Épique, Légendaire) et légal / illégal : infobulle et détails. Réglage dans F7, onglet Objets,
  enregistré dans `union-inventory-csx/item-infos.json`.

## Sac visible et sac jeté
- `UixService.Worn` (synchronisé par le serveur) dit qui porte quel sac. Chaque écran accroche le modèle avec `BoneMergeTarget`, teinté comme
  au sol. Première personne : ombre seule. Corps caché par DXRP : sac caché.
- DXRP recopie sur le cadavre (`DeadBody`) tout ce que le corps portait : la copie du sac est retirée. Un joueur assommé
  (`RagdollAppearance`) garde la sienne.
- Jeter le sac porté : tirer son titre vers le bas (`UixHost.DropPack`). Il tombe devant le joueur avec son contenu. **Absent de la version C#.**
- Sac, objet ou arme au sol : enregistré dans `chests/sol-*.json`, avec le même journal que les coffres (joueur et sac écrits ensemble). Après un arrêt ou un
  crash, il revient là où il a été posé. Il disparaît après 10 minutes (sac) ou 5 minutes (objet, arme) de serveur allumé ; le délai
  repart de zéro au redémarrage, l'arrêt ne compte pas. L'utilisateur prévoit un anti-crash qui garde les joueurs sur place quelques minutes.
- F7, onglet « Au sol » : durée (1 à 1440 minutes) et « gardés / perdus au redémarrage », séparément pour les sacs et pour les objets
  (`ground.json`). « Perdus » efface au démarrage ce qui était au sol, sur toutes les cartes. Fichier illisible : réglages de départ, rien n'est écrit.

## Vendeur (PNJ)
- F7, onglet Vendeurs : placer devant soi, « Mettre ici », retirer. Enregistrés par carte dans `union-inventory-csx/shop.json`, recréés
  au démarrage ou s'ils disparaissent. Onglet Objets : prix, 0 = pas en vente. Fichier illisible : rien ne se vend, rien n'est réécrit.
- Prix de départ : sacs 1000 / 8000 / 30000 (`Backpack.cs`). Pain 15, eau 10, trousse 150, radio 300, téléphone 500 : **choisis sans
  l'utilisateur**. Clés à 0. Argent, carte bancaire et armes ne se vendent jamais.
- « Liquide » : billets `cash` de l'inventaire, puis portefeuille DXRP. « Banque » : solde DXRP, sans exiger la carte bancaire.
- `UixHost.Buy` : place vérifiée avant, objet remis après le débit, remboursé sinon (même si le joueur est parti). Le joueur envoie le
  prix vu : s'il a changé, l'achat est refusé. Un sac acheté s'équipe si le joueur n'en porte pas.
- **Marché noir** : F7, « Placer un marché noir devant moi ». Même vendeur, autre tenue (`UixSellerSpot.Black`). Il ne vend que les articles
  `UixItem.BlackMarket`, que le vendeur normal ne vend pas. Paiement en liquide (`Buy`) ou en argent sale (`BuyDirty`, objet `dirty_money`),
  jamais en banque. Premier article : `up9_chargeur_long`, 2500, prix **choisi sans l'utilisateur**.

## Coffres
- F7, onglet Coffres : placer devant soi, « Mettre ici », retirer, choisir l'accès. 24 cases et 50 kg, comme `StorageComponent`.
  100 coffres au plus. Liste par carte dans `chests.json`, contenus dans `chests/` (2 copies + somme de contrôle).
- Accès : Personnel (défaut, chacun son contenu), Public, Métiers (plusieurs possibles ; vide : personne). **Ces trois modes sont choisis sans
  l'utilisateur** : le C# laissait la règle au mode de jeu et refusait par défaut. Personnel et partagé gardent des contenus séparés.
- Un coffre retiré garde son contenu et reste dans la liste (« Remettre ici »). Coffre ou liste illisible : fermé, rien n'est réécrit.
- Échange joueur / coffre : écrit d'abord dans `pending.json`, puis dans les deux sauvegardes ; rejoué après une coupure. Si le joueur ne peut pas être écrit, l'échange est annulé. Après une coupure, tant que ce journal
  n'est pas appliqué, aucune autre sauvegarde de joueur n'est lue ni écrite.
- Une arme rangée garde `StoredBy` : si DXRP la rend après un crash, le doublon est retiré même si elle est au coffre.
- Ni jeter ni utiliser depuis un coffre : « Utiliser » y prend l'objet. Modèle : casier du moteur, avec sa porte.

## Ouvrir le catalogue à un autre module
- `UixCatalog.Declare( module, UixItem )` ajoute un objet, ou met à jour celui du même module. Réponse null : accepté ; sinon, la raison. Un objet
  Union ou d'un autre module ne se remplace pas ; ni arme ni sac. À appeler **chez le serveur et chez chaque joueur**, toutes les quelques secondes :
  un rechargement de script vide la liste. Le module livre l'icône, 192 x 192, dans son dossier `icons/`.
- `UixCatalog.Lookup( id )` : l'objet, ou null, sans recréer un catalogue.
- `UixHost.Exchange( joueur, à retirer, à donner, commit )` : retire plusieurs objets et en donne un, en une seule sauvegarde, tout ou rien.
  `commit` faux : essai à blanc, place et poids compris. Une arme ne se consomme pas par là.
- Un objet dont le module est absent reste dans sa case, mais il est traité comme une arme inconnue : 1000 g et pile de 1. Il redevient normal au retour du module.
- Exemples : `ufa_link.csx` (fabrication), `ume_link.csx` (soins). **Ne pas renommer ces trois membres.**

## Autres addons
- `union-sbox-bank` : `ub_link.csx` appelle `UixCatalog.Find`, `UixHost.Find / View / PickUp / Changed`, `UixInventory.Everything / Backup /
  Restore / Save / Revision / Dirty / Closing`, `UixStore.Write`. **Ne pas renommer ces membres.** Les objets `cash`, `dirty_money` et
  `bankcard` sont déclarés ici, leurs icônes sont livrées par la banque.
- `union-sbox-RTM` efface aussi les touches 1-9 et la molette de DXRP : sans conflit, l'inventaire lit le clavier directement.
- `union_sbox_weapons` : numéros de série. Aucune dépendance, seulement des étiquettes (tags) sur l'objet de l'arme. `uix_game.csx` range
  `serie-<numéro>` dans `UixWeaponState.Serial` et le repose à la sortie, sinon `serie-aucune` ; `serie-rangee` est posée juste avant de retirer
  une arme qui entre dans l'inventaire. Sans ce module, ces étiquettes n'ont aucun effet. **Ne pas les renommer.**
- `union_sbox_weapons`, accessoires : `UnionWeaponsInventory.csx` appelle les mêmes membres que la banque, plus les cases `Pocket / Hands / Pack`. L'objet `up9_chargeur_long` est déclaré ici et aussi là-bas : **garder le même identifiant**. Une arme
  ressortie garde toutes ses balles (`Restore` ne plafonne plus à `MaxAmmo`), car le chargeur long est remonté un instant après.
- `union_sbox_status` (C#) gère faim et soif. Pain et eau n'ont donc aucun effet ici.

## Derniers résultats (1er janvier 2027, s&box 26.12.26)
- 2 janvier 2027, après l'ouverture du catalogue : 112 tests réussis sur 112 lancés, dont T110 à T115. Les 12 tests réseau n'ont pas été relancés : le dépôt
  compilé du moteur n'est plus sur ce PC. En jeu, par script, seul : objets déclarés par deux modules, montrés avec leurs icônes, proposés par le vendeur, échangés par un établi, gardés après relance.
- Banc : 118 réussis sur 118, dont R02 (numéro de série rangé avec l'arme), T95 à T97 et U08 (marché noir).
- Marché noir, en jeu par script : placé, ouvert, payé en liquide et en argent sale, refusé si l'argent sale manque ou si le prix a changé.
- Numéro de série, en jeu par script avec `union_sbox_weapons` : rangée, ressortie, jetée, tombée à la mort, ramassée par un joueur factice, relue après relance.
- Test `L01` de la banque : réussi avec les coffres (il avait échoué plus tôt, pendant une modification de la banque).
- En jeu, seul, dans l'éditeur. Les actions ont été appelées par script, pas au clavier ni à la souris : don F7, déplacer, séparer,
  utiliser, jeter, ramasser, USP rangé / sorti / changé à la molette / jeté en main / ramassé, relecture après relance. Aucun doublon.
- Même façon, plus tard : changement de sac, mort avec l'USP en main (chance forcée à 100), sac et arme au sol de chaque côté du corps,
  fouille refusée mort ou de loin, objet pris, sac repris entier, raretés dans F7.
- Vendeur, en jeu par script : placé, déplacé, présent après relance, achats en banque et en liquide avec l'argent DXRP, refus sans argent,
  prix changé dans F7.
- Coffre, en jeu par script : placé, déplacé, rangé et repris un objet, refus au mauvais métier, fermé en s'éloignant, contenu gardé après relance,
  retiré depuis F7. Vendeur et objet jeté revérifiés avec la vue tournée de 90°.
- Sac, en jeu par script : visible à la 3e personne, ombre seule à la 1re, couleur changée avec le sac premium, jeté devant le regard, repris
  avec son contenu, au sol et non sur le cadavre après la mort. Pas vu par un autre joueur.
- Objet au sol, en jeu : revenu à sa place après relance, ramassé. Serveur dédié tué puis relancé : pain et arme DXRP revenus, arme avec son modèle.
- Sac au sol, en jeu : revenu à sa place après relance de la partie, repris avec son contenu. Serveur dédié : sac chargé, serveur tué d'un coup,
  sac revenu à la relance.
- Serveur dédié local : démarrage complet, aucune erreur de script, un coffre recréé au démarrage. Aucun joueur connecté.

## Corrigé
1. `SteamId` : Breen refuse la conversion, `.Value` et les comparaisons. Seul `long.TryParse( x.SteamId.ToString() )` passe.
2. `ReferenceEquals` remplacé par `!=`.
3. `Application` et `InputFocus` n'existent pas dans Breen : voir `HasScreen()` et `Typing()`.
4. Méthodes d'extension de DXRP sur un DTO (`Content`, `PrefabPath`, `DisplayName`) introuvables à l'exécution : appeler
   `GameModeEquipmentDtoExtensions.X( dto )`. Le banc ne l'a pas vu ; seul l'essai en jeu l'a montré.
5. `MouseVisibility` n'existe pas à l'exécution, alors que le script compile. Inutile : le curseur apparaît dès qu'un panneau
   `pointer-events: all` est visible. U02 passe maintenant par `Tick` pour attraper ce genre de faute.
6. À la mort, DXRP pose le cadavre avant de prévenir les addons : les recherches de place et d'accès ignorent donc les objets mobiles
   (`IgnoreDynamic`). Sinon l'arme ne tombait pas. Vu seulement en jeu.
7. `ClothingContainer` refusé à l'exécution (le script compile) : le vendeur porte des modèles attachés avec `BoneMergeTarget`.

8. L'objet du joueur ne tourne pas avec la vue : coffre, vendeur, objet jeté et sac partaient dans une direction fixe. Voir `Facing` (`AimRay`).
9. Coffre et vendeur étaient posés 4 unités au-dessus du sol.
10. Un serveur dédié n'a pas les traductions et envoie « #roleplay.job.citizen.name » : le joueur traduit ce qu'il reçoit (`UixText`).
    `Language` est refusé à l'exécution, `LabelResolver.ResolveText` de DXRP passe.

## Pas porté depuis la version C#
Armes lâchées au changement de métier / à l'arrestation, entités DXRP,
webhooks. Comme en C#, un objet consommé n'a pas d'effet (faim, soin).

## Reste à faire pour le prototype
- Vraies touches 1-9, molette, I, K, F7, vrai glisser à la souris, et saisie dans le chat en même temps.
- Un joueur distant sur serveur dédié : armes, noms traduits, coffre partagé à deux, F7 avec et sans la permission `admin`, sauvegarde après redémarrage du serveur.
- Doublon d'instantané après un vrai crash (voir plus bas).
- Sur une petite fenêtre, la barre 1-9 recouvre le bord du HUD de DXRP.
- Ne pas l'activer en même temps que la version C#.
- Le panel est sur F7 : s&box réserve F6 à l'enregistrement vidéo (`core/cfg/user_keys_default.vcfg`).

## Lancer
- Éditeur : ouvrir `csx/union_inventory_csx.sbproj`. En partie, les sauvegardes vont dans `data/dxura/rp/union-inventory-csx/`.
- Serveur : `+game` refuse un `.sbproj` de type addon. Essai local fait avec un petit projet `Type: game`, `PackageReferences: ["dxura.rp"]`,
  `StartupScene: scenes/game.scene`, contenant les scripts.
- Serveur DXRP réel : DXRP n'injecte les `.dxaddon` locaux que dans l'éditeur. L'addon doit être publié puis ajouté au mode de jeu.

## Version C# : constat du même jour
- Après un démarrage propre de l'éditeur, le moteur ne charge que le C# de `dxura.rp`, pas celui de `Code/` (projet de type addon) :
  « passerelle DXRP démarrée » apparaît, mais pas « système C# actif ». Vu sur une copie du projet.
  Un rechargement à chaud complet l'inscrit ensuite, d'où les sessions où ça marchait.
- Corrigé pour le développement par `Editor/UnionAddonCodeLoader.cs` (message « C# de … chargé dans le jeu »). Testé à froid
  sur deux copies, dont une complète. Passe par des membres internes du moteur : à revérifier après une mise à jour de s&box.
- Aucun effet sur un serveur : `Package.MountAsync` ne monte que le contenu. Sur un vrai serveur, seule la version `.csx` peut tourner.

## Faits utiles
- Règle anti-doublon : l'arme reste dans sa case ; celle en main est une copie donnée avec `canDrop: false`, que DXRP ne
  peut ni jeter ni mettre dans ses instantanés.
- Les instantanés DXRP (300 s par défaut) rendent les armes jetables après un redémarrage : une arme rangée juste avant
  un crash peut revenir en double. Lu dans le code ; concerne aussi la version C#. Parade dans `UixHost.RemoveSnapshotCopies`.
- Breen refuse : namespace, partial, record, struct, interface, classe générique, champ static modifiable,
  propriété init/private set, tuple dans une signature, ConCmd, Razor, async void.

## Banc
Variables : `SBOX_ENGINE` (dépôt Facepunch/sbox-public compilé), `DXRP_DLL` (package.dxura.rp.dll). SDK .NET 11.
Depuis `tests/banc`, `dotnet build`, puis lancer `Sandbox.Test.Engine.dll test ../../Assets/scripts ../scripts` (`FILTRE=N,U` pour choisir).
