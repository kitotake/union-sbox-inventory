# Union Inventory : rapport du patch DXRP

Claude · 31 décembre 2026

## Verdict

Le patch `union-inventory-dxrp-final.patch` s’applique sans conflit sur `union-sbox-inventory_1.zip` et les **236 tests passent**. Rien n’a été compilé ni joué dans s&box ou DXRP : **ce n’est pas encore validé pour la production**.

## Appliquer le patch

À faire dans un dossier d’essai, jamais dans le vrai projet. Adapte le chemin du zip, puis colle le bloc PowerShell **en une seule fois** : il s’arrête à la première erreur et n’agit que par chemins complets.

```powershell
& {
  $ErrorActionPreference = "Stop"
  $zip    = "C:\chemin\vers\union-sbox-inventory_1.zip"   # à adapter
  $patch  = "D:\NEW\Gameplay\sbox\union-rp\resources\union-sbox-inventory\union-inventory-dxrp-final.patch"
  $essai  = "D:\NEW\Gameplay\sbox\essai-union"

  Expand-Archive -LiteralPath $zip -DestinationPath $essai
  $projet = "$essai\union-sbox-inventory"
  Remove-Item -Force -LiteralPath "$projet\.git"
  git -C $projet init
  git -C $projet -c core.autocrlf=false apply --check $patch
  if ($LASTEXITCODE -ne 0) { throw "Le patch ne s'applique pas." }
  git -C $projet -c core.autocrlf=false apply $patch
  git -C $projet status --short
}
```

Somme SHA-256 attendue du patch : `c637b63c6763270bbd4ffea5a3a1d4f7eeff8226f1400a8e4f0fbc008df23b39` (majuscules ou minuscules). `Remove-Item` ne vise que le fichier `.git` de la copie. Dans le vrai projet, ce fichier relie le sous-module à `union-rp` : ne le supprime jamais.

Pour l’appliquer ensuite dans le vrai dépôt, sans `git init` ni suppression : valider d’abord la version corrigée, créer une branche (`git switch -c items-dxrp`), puis lancer `git -c core.autocrlf=false apply --check` suivi de `apply`. Annulation : `git apply -R` avec le même fichier.

L’ancien `items-dxrp-en-attente.patch` est remplacé : ne l’applique pas.

## Résultats des tests

Exécutés avec le SDK .NET 8.0.134 sur une extraction neuve du zip après application du patch.

| Suite | Réussis | Échecs |
| --- | --- | --- |
| Core.Tests | 80 | 0 |
| Game.Tests | 61 | 0 |
| Inventory.Functional.Tests | 24 | 0 |
| Dxrp.Tests | 5 | 0 |
| DxrpItems.Tests (les miens) | 66 | 0 |
| **Total** | **236** | **0** |

- Les 204 tests précédents sont inclus : les 170 de ta version et mes 34, devenus 66. J’ai ajusté deux de mes assertions, car les entités sont désormais prises en charge.
- Dans les tests de ta version, seul `SandboxStubs.cs` change.
- Un test aléatoire de 6 000 opérations avec pannes injectées, rejoué avec 10 autres graines, n’a trouvé ni copie ni perte, en mémoire comme sur disque.
- Ces tests tournent contre des substituts de s&box et de DXRP. Les noms et signatures DXRP utilisés ont en plus été contrôlés dans ta DLL.

Pour les rejouer : `dotnet run --project tests/<Suite>` (avec un SDK antérieur à .NET 11, définir d’abord `$env:TestFramework="net8.0"`).

## Ce que contient le patch

34 fichiers : 25 modifiés, 9 ajoutés, aucun supprimé.

- **Objets DXRP** (`Code/Dxrp`) : équipements rangés, stockés, déposés puis rééquipés avec leurs munitions ; entités neuves (nourriture, boissons) qui apparaissent à l’utilisation ; icônes, description et prix lus dans le mode de jeu.
- **Objets Union et natifs** : conservés ; `CanDrop`, `CanStore` et prix ajoutés.
- **Diagnostic** : commande `union_items_report` et fichier des valeurs à compléter.
- **Interface** : nom sur les cases, quantité sur la barre rapide, prix dans le détail.
- **Addons** : API décrite dans `docs/API_ITEMS.md`.

### Corrections demandées

- **`SandboxStubs.cs`** : la fusion ne produisait aucun marqueur de conflit, mais elle laissait deux surcharges `Get<T>` en double. Il n’en reste qu’une.
- **`Container.Retype()`** : tu n’as pas précisé les corrections attendues, voici les défauts trouvés et corrigés. Les piles au-delà du nouveau maximum étaient ignorées. Un ajout pouvait ensuite les rogner. Après un changement de maximum ou de poids, la sauvegarde pouvait être refusée en entier au chargement.
- Une quantité que la sauvegarde ne justifie pas reste refusée. Les sauvegardes écrites avant ce patch gardent l’ancien contrôle des quantités.

## Duplication et perte

Couvert par les tests : sauvegarde en panne, erreur DXRP avant ou après le don ou le retrait, double demande, apparition d’entité ratée, rechargement, mort, arrestation.

Risques qui restent :

- Arrêt du serveur entre la sauvegarde d’un retrait et son effet : l’objet est perdu, jamais dupliqué.
- Les objets au sol ne survivent pas à un redémarrage. Ceux jetés volontairement expirent après 300 s, comme avant. Ceux retirés par une règle n’expirent pas.
- Une arme rééquipée quitte l’inventaire Union : DXRP ne sauvegarde pas l’équipement porté.
- Une entité apparue relève de DXRP et de ses règles de nettoyage.

## Mort, fouille et confiscation

Elles ne s’appliquent qu’aux objets DXRP rangés. Un objet retiré est posé au sol, jamais détruit.

| Situation | Effet |
| --- | --- |
| Mort | Posés au lieu de la mort si `DropPocketsOnDeath` est actif ; rien en prison ou en mini-jeu |
| Changement de métier | Posés si `DropPocketsOnJobChange` est actif |
| Arrestation | Armes et outils posés au lieu d’arrestation ; entités conservées |
| Mort, prison, mini-jeu, étourdi au taser | Aucune manipulation d’inventaire |
| Fouille | DXRP n’a pas de fouille par la police ; la vue de poche réservée à l’équipe ne voit pas l’inventaire Union |

## Choix à confirmer

J’ai pris ta demande de finalisation comme un accord sur le plan proposé.

- Aucun poids n’est inventé : un objet DXRP sans poids reste refusé.
- Les vêtements, accessoires et skins restent au portail.
- Sous DXRP, la barre Union passe sur Alt + chiffre et sa molette est désactivée.
- L’arrestation pose les armes rangées. `KeepEquipmentOnArrest: true` les laisse au joueur.
- Ajouts au-delà du plan : règles de changement de métier et blocage pendant l’étourdissement.

## À faire sur ton serveur

1. Compiler dans s&box et lancer le serveur avec ton mode de jeu.
2. Exécuter `union_items_report`, saisir les poids dans `item-overrides.json`, puis relancer la commande. Le rapport donne la liste réelle de tes objets, absente de l’archive.
3. Essayer en priorité : Alt + chiffre (Alt sert aussi à marcher dans s&box par défaut), arrestation d’un joueur distant, apparition d’une entité, rangement d’arme en multijoueur, icônes et interface.

À savoir : pain, eau et trousse de soin restent consommés sans effet, et les objets natifs gardent un poids par défaut de 1 000 g. Un addon DXRP publié ne peut pas encore référencer le code d’Union.
