# Atelier Igo – AAFJ (version sans serveur)

Application de suivi de l'atelier Igo (jeu de go) de l'association AAFJ :
élèves, séances et présences, parties et classement ELO converti en grades **kyu / dan**.

> Branche `serverless_igo` : **application web installable (PWA)** qui fonctionne sur n'importe quel téléphone ou ordinateur,
> **sans serveur ni base de données**. Les données sont dans une **feuille Google Sheets** du compte de l'association.
> La version avec serveur (ASP.NET + base SQLite) reste sur la branche `main`.

- **.NET 10 / Blazor WebAssembly** : le code s'exécute dans le navigateur. Hébergement statique gratuit sur GitHub Pages.
- **Connexion Google** : seuls les comptes avec qui la feuille est partagée peuvent l'utiliser.
- **Français / japonais** : la langue de l'interface se choisit sur l'écran de connexion et dans l'en-tête (FR / 日本).
  Par défaut, c'est la langue du navigateur. La feuille Google reste en français (onglets, en-têtes, valeurs).
- **Administrateur** : `aafj.igo@gmail.com`, propriétaire de la feuille.
- **Mise en service** : voir **[docs/CONFIGURATION-GOOGLE.md](docs/CONFIGURATION-GOOGLE.md)**.

## Architecture

```
Téléphone / ordinateur (navigateur)
 └─ PWA Blazor WebAssembly  (GitHub Pages, fichiers statiques)
     ├─ Connexion OAuth 2.0 par redirection → jeton de l'utilisateur (portée drive.file)
     ├─ Google Sheets API        → lecture / écriture de la feuille de l'atelier
     └─ Google Drive API         → droits de l'utilisateur, gestion du partage (administration)
```

- **Droits = partage de la feuille** :
  - propriétaire ou compte listé dans `Acces:Administrateurs` → **administrateur** ;
  - **Éditeur** → **responsable** (saisie) ;
  - **Lecteur** → **consultation seule**.
  Google applique lui-même ces droits : un compte sans partage ne peut rien lire.
- **L'ELO n'est pas stocké** : il est recalculé dans le navigateur en rejouant toutes les parties à chaque chargement. Conséquences :
  - deux responsables peuvent enregistrer une partie en même temps sans rien écraser ;
  - une correction faite directement dans la feuille (mauvais résultat, partie supprimée) se répercute automatiquement sur les classements.
- **Concurrence** : chaque écriture relit l'onglet concerné pour retrouver la bonne ligne. Si deux inscriptions simultanées obtiennent
  le même identifiant (ou le même numéro de séance ou de partie), la plus récente est renumérotée automatiquement.
- **Données fraîches** : la feuille est relue toutes les 45 s lors de la navigation, et à la demande avec le bouton ⟳.

## La feuille Google

| Onglet | Colonnes | Remarques |
|---|---|---|
| `Eleves` | Identifiant, Nom, Prénom, Niveau, N° classe, Grade de départ, Actif, Inscrit le, Notes | Identifiant `2026-001` ; niveau `6e` … `Tle` ; actif `oui`/`non` |
| `Seances` | Id, Date, Thème, Lieu, Notes, Créée par | Date `2026-12-16` (ou `16/12/2026`) |
| `Presences` | Séance, Élève, Enregistrée le | Une ligne par élève présent (n° de séance + identifiant élève) |
| `Parties` | Id, Date, Noir, Blanc, Résultat, Goban, Handicap, Séance, Commentaire, Saisie par | Résultat `Noir`, `Blanc` ou `Nulle` |
| `Classement` | Rang, Identifiant, Élève, Classe, Grade, ELO, Parties, Mis à jour le | **Réécrit par l'application**, à ne pas modifier |

- Les colonnes sont retrouvées par leur **en-tête** : on peut les réordonner ou en ajouter d'autres.
- Une ligne illisible est ignorée et signalée dans *Administration → Maintenance*.
- Les onglets et en-têtes manquants sont créés par le bouton **« Préparer la feuille »**.

## Fonctionnalités

Identiques à la version avec serveur :
- **Élèves** : classement, recherche, filtre par niveau, fiche avec courbe ELO, parties et présences.
- **Séances** : création, recherche, appel par cases à cocher, assiduité sur une période.
- **Nouvelle partie** : aperçu de l'effet sur l'ELO et les grades avant validation, suggestion de handicap.
- **Parties** : historique, suppression d'une erreur de saisie.
- **Administration** : inscriptions (identifiant automatique ou imposé, ex. `2024-015`), fiches élèves, suppression d'un élève (administrateur) ; **droits d'accès** (partage de la feuille : ajouter, changer le rôle, retirer) ;
  maintenance (passage à l'année suivante, structure de la feuille, lignes ignorées).

### ELO et grades

100 points par grade, avec 2000 = 1 kyu et 2100 = 1 dan (échelle EGD), de 30 kyu à 9 dan.
`K` = 40 pendant les 10 premières parties, puis 24. Chaque pierre de handicap vaut 100 points. Poids 0,5 / 0,75 / 1 en 9×9 / 13×13 / 19×19.
Les paramètres sont dans la section `Elo` de `wwwroot/appsettings.json`.

## Développement

```bash
dotnet test                                    # tests (domaine, ELO, couche Google Sheets avec un faux serveur)
dotnet run --project src/AafjIgoAtelier.Pwa    # http://localhost:5098
```

```
src/AafjIgoAtelier.Core     Domaine : élèves, séances, parties, ELO et grades
src/AafjIgoAtelier.Donnees  Clients REST Google Sheets / Drive et « classeur » en mémoire
src/AafjIgoAtelier.Pwa      Application Blazor WebAssembly (pages, connexion Google, PWA)
tests/AafjIgoAtelier.Tests  Tests unitaires, dont un faux serveur Google Sheets en mémoire
```

La CI (GitHub Actions) compile, lance les tests, publie la PWA et vérifie dans Chrome sans interface que l'application démarre.
Elle déploie ensuite sur GitHub Pages.

## Traductions

Les textes de l'interface sont écrits en français dans le code, entourés de `T("…")`, par exemple `@T("Séances")`.
Leur traduction japonaise est dans `src/AafjIgoAtelier.Core/Langues/TextesJaponais.cs`.
Un test fait échouer la CI si un texte n'a pas de traduction japonaise ou si ses paramètres `{0}` diffèrent.
Pour ajouter une langue, il faut une nouvelle valeur de `Langue` et un nouveau dictionnaire sur le même modèle.
