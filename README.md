# Atelier Igo – AAFJ

Application web de suivi de l'atelier Igo (jeu de go) de l'association AAFJ :
élèves, séances et présences, parties et classement ELO converti en grades **kyu / dan**.

- **.NET 10 / Blazor Server**, base **SQLite** (ou PostgreSQL), conteneur Docker prêt à déployer.
- **Connexion uniquement par compte Google**, réservée aux responsables de l'atelier et de l'association.
- Administrateur initial : `veterini@gmail.com` (configurable).

## Fonctionnalités

| Page | Contenu |
|---|---|
| **Élèves** (`/`) | Accueil : classement de tous les élèves (grade, ELO, progression), recherche par nom / identifiant, filtre par niveau. |
| **Fiche élève** (`/eleves/2026-001`) | Grade, ELO, rang, bilan victoires/défaites, courbe d'évolution, dernières parties, présences. |
| **Séances** (`/seances`) | Création d'une séance, recherche des anciennes séances (dates, thème, lieu), onglet *Assiduité* (taux de présence par élève sur une période). |
| **Détail séance** (`/seances/{id}`) | Appel (cases à cocher, filtre par nom / niveau), parties jouées pendant la séance, modification / suppression. |
| **Nouvelle partie** (`/parties/nouvelle`) | Choix de Noir et Blanc, résultat, goban 9/13/19, handicap (avec suggestion), séance ; **aperçu de la variation d'ELO et des grades avant validation**. |
| **Parties** (`/parties`) | Historique ; suppression d'une partie erronée (recalcul automatique de tous les ELO). |
| **Administration** (`/admin`) | Inscription et modification des élèves, recherche ; pour les administrateurs : **droits d'accès** (comptes Google autorisés et rôles) et maintenance (passage à l'année suivante, recalcul des ELO). |

### Élèves

- **Identifiant unique** `{année d'inscription}-{rang d'inscription}`, attribué automatiquement : `2026-001`, `2026-002`…
  L'année est l'année de la rentrée scolaire (une inscription en mars 2027 compte pour 2026) ; elle reste modifiable à l'inscription.
  La recherche accepte `2026-7` comme `2026-007`.
- **Classe** : niveau (6e, 5e, 4e, 3e, 2de, 1re, Tle) + numéro (ex. « 5e2 », « Tle 3 »).
- **Grade de départ** choisi à l'inscription (25 kyu par défaut), corrigeable ensuite (l'historique est alors rejoué).

### Droits d'accès

| Rôle | Droits |
|---|---|
| Responsable atelier | Tout sauf la gestion des droits d'accès et la maintenance |
| Responsable AAFJ | Idem |
| Administrateur | Tout, dont l'onglet *Droits d'accès* |

Un compte Google non listé (ou désactivé) est refusé après l'authentification Google. Une révocation prend effet en moins de 5 minutes, même sur une session ouverte. On ne peut ni se retirer ses propres droits d'administrateur, ni supprimer le dernier administrateur.

## Le système ELO et les grades

**Correspondance ELO → grade** (échelle inspirée de la base européenne de go, EGD) : 100 points par grade.

| ELO | Grade |
|---|---|
| 2100 – 2199 | 1 dan (… jusqu'à 9 dan) |
| 2000 – 2099 | 1 kyu |
| 1500 – 1599 | 6 kyu |
| 1000 – 1099 | 11 kyu |
| 100 – 199 | 20 kyu |
| -900 – -801 | 30 kyu (plancher) |

Un élève inscrit à un grade démarre au milieu de la plage (ex. 20 kyu → 150).

**Calcul après chaque partie** : `variation = K × poids × (résultat − espérance)` avec
`espérance = 1 / (1 + 10^((ELO adverse − ELO effectif) / 400))`.

- `K` = 40 pendant les 10 premières parties d'un élève, puis 24 (progression rapide au début).
- **Handicap** : chaque pierre donne à Noir un bonus de 100 points dans le calcul de l'espérance (1 pierre = partie sans komi ≈ ½ pierre). Gagner avec handicap rapporte donc moins.
- **Taille du goban** : poids 0,5 en 9×9, 0,75 en 13×13, 1 en 19×19.
- Une victoire entre deux débutants de même niveau rapporte +20 : environ 5 victoires pour gagner un grade.

Tous ces paramètres sont dans la section `Elo` de `appsettings.json` ; après modification, utilisez *Administration → Maintenance → Recalculer*.

## Configuration de la connexion Google (obligatoire)

1. Aller sur <https://console.cloud.google.com/> et créer un projet (ex. « Atelier Igo AAFJ »).
2. *API et services → Écran de consentement OAuth* : type **Externe**, nom de l'application, e-mail de contact. Portées : `email`, `profile` (non sensibles, pas de validation Google nécessaire). Passer l'application en **Production**.
3. *API et services → Identifiants → Créer des identifiants → ID client OAuth* :
   - Type : **Application Web**
   - URI de redirection autorisés :
     - `https://localhost:7082/signin-google` (développement)
     - `https://VOTRE-DOMAINE/signin-google` (production)
4. Récupérer l'**ID client** et le **code secret**, puis les fournir à l'application :
   - en développement : `dotnet user-secrets set "Authentication:Google:ClientId" "…"` et `… "Authentication:Google:ClientSecret" "…"` dans `src/AafjIgoAtelier.Web` ;
   - en production : variables d'environnement `Authentication__Google__ClientId` et `Authentication__Google__ClientSecret`.

## Lancer en local

```bash
cd src/AafjIgoAtelier.Web
dotnet user-secrets set "Authentication:Google:ClientId" "xxx.apps.googleusercontent.com"
dotnet user-secrets set "Authentication:Google:ClientSecret" "xxx"
dotnet run --launch-profile https
```

Ouvrir <https://localhost:7082> et se connecter avec `veterini@gmail.com`. La base SQLite est créée automatiquement dans `src/AafjIgoAtelier.Web/data/`.

Tests : `dotnet test` à la racine.

## Paramètres

| Clé (`appsettings.json` / variable d'environnement) | Rôle | Défaut |
|---|---|---|
| `Acces:AdministrateursInitiaux` / `Acces__AdministrateursInitiaux__0` | Comptes toujours administrateurs | `veterini@gmail.com` |
| `Database:Provider` | `Sqlite` ou `Postgres` | `Sqlite` |
| `Database:DataDirectory` | Dossier du fichier SQLite et des clés de chiffrement | `data/` |
| `ConnectionStrings:Atelier` | Chaîne de connexion (obligatoire avec Postgres) | – |
| `Authentication:Google:ClientId` / `ClientSecret` | Identifiants OAuth Google | – |
| `DisableHttpsRedirection` | `true` derrière un proxy qui gère HTTPS | `false` (`true` dans l'image Docker) |

Le schéma de base est créé au premier démarrage (`EnsureCreated`). Avant de faire évoluer le modèle de données une fois en production, passer aux migrations EF Core (`dotnet ef migrations add Initial`).

## Hébergement

Voir [docs/HEBERGEMENT.md](docs/HEBERGEMENT.md) pour la comparaison des options et la procédure recommandée.
En résumé : **un petit VPS avec Docker Compose** (dossier [`deploy/`](deploy)) : HTTPS automatique avec Caddy, base SQLite sur un volume, sauvegarde quotidienne par `deploy/sauvegarde.sh`.

```bash
cd deploy
cp .env.exemple .env   # renseigner DOMAINE, GOOGLE_CLIENT_ID, GOOGLE_CLIENT_SECRET
docker compose up -d --build
```

## Structure

```
src/AafjIgoAtelier.Core    Domaine (élèves, séances, parties, utilisateurs), ELO et grades – sans dépendance
src/AafjIgoAtelier.Web     Application Blazor Server : authentification Google, EF Core, pages
tests/AafjIgoAtelier.Tests Tests unitaires (grades, ELO, identifiants, classes)
deploy/                    Docker Compose + Caddy + script de sauvegarde
```
