# Sauvegardes

Dossier `FileSystem.Data/union-inventory` sur l'hôte :

- `characters/`, `chests/` : deux copies alternées (`.0`, `.1`) avec somme de contrôle.
- `purchases/` : achat de sac en cours, par personnage.
- `pending.json` : journal d'un transfert personnage/coffre, rejoué à la prochaine lecture ou écriture.
- `pending.json.<horodatage>.corrupt` : journal illisible mis de côté.

Format version 2 ; la version 1 reste lue. Le champ `LastPurchase` est ajouté sans changement de version.

## Sauvegarde externe (à mettre en place par l'exploitant)

Le module n'en fait pas. Serveur arrêté, copier le dossier `union-inventory` en entier vers un autre disque, avant chaque mise à jour et à intervalle régulier. Restaurer le dossier entier, jamais un fichier isolé d'un transfert, et le synchroniser avec la base de l'économie pour éviter les incohérences sur les achats.

## Limites

Objets au sol non persistés. Si une copie est corrompue, la précédente est utilisée et la dernière modification peut être perdue.
