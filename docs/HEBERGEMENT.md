# Choix de l'hébergement

L'application est un unique conteneur Docker (ASP.NET Core / Blazor Server) avec une base SQLite.
Blazor Server garde une connexion WebSocket ouverte par utilisateur : il faut donc un hébergement
qui fait tourner l'application **en continu** (pas de « mise en veille » agressive) et qui accepte les WebSockets.
Les besoins sont très modestes (quelques responsables connectés, quelques dizaines d'élèves).

| Option | Coût indicatif | Points forts | Points faibles |
|---|---|---|---|
| **1. VPS + Docker Compose** (OVHcloud, Hetzner, Scaleway…) — *recommandé* | quelques €/mois | Simple, peu cher, données en Europe (en France chez OVH/Scaleway), SQLite sur disque, HTTPS automatique avec Caddy | Mises à jour système et sauvegardes à votre charge |
| **2. Azure App Service** (Linux, conteneur ou code) | offre gratuite F1 limitée ; offre Basic B1 payante | Plateforme naturelle pour .NET, déploiement depuis GitHub Actions, certificats gérés | Le niveau gratuit F1 n'est pas adapté à la production (60 min de CPU/jour, pas de SLA, pas d'*Always On*) ; B1 nettement plus cher qu'un VPS |
| **3. PaaS conteneur** (Render, Fly.io, Railway…) + PostgreSQL managé (Neon, Supabase…) | gratuit à ~10 €/mois selon offre | Aucun serveur à administrer, déploiement à chaque push | Les offres gratuites mettent l'application en veille ; SQLite demande un volume persistant → préférer `Database:Provider=Postgres` |

**Recommandation** : option 1 (VPS). C'est la plus économique et la plus prévisible pour une association,
et tout est fourni dans le dossier `deploy/`. Si personne ne souhaite administrer un serveur, l'option 3 avec
PostgreSQL est la plus simple ; l'option 2 se justifie si l'association a déjà un abonnement Azure
(ex. crédits associatifs Microsoft).

## Procédure – option 1 (VPS)

1. Louer un VPS Linux (1 vCPU / 1–2 Go de RAM suffisent), installer Docker :
   `curl -fsSL https://get.docker.com | sh`
2. Faire pointer un nom de domaine (ou sous-domaine, ex. `igo.aafj.fr`) vers l'adresse IP du serveur.
3. Dans la console Google Cloud, ajouter l'URI de redirection `https://igo.aafj.fr/signin-google`.
4. Sur le serveur :
   ```bash
   git clone https://github.com/Veterini/aafj-igo-atelier.git
   cd aafj-igo-atelier/deploy
   cp .env.exemple .env && nano .env      # DOMAINE, GOOGLE_CLIENT_ID, GOOGLE_CLIENT_SECRET
   docker compose up -d --build
   ```
5. Sauvegarde quotidienne : `crontab -e` puis
   `0 3 * * * /home/<utilisateur>/aafj-igo-atelier/deploy/sauvegarde.sh`
   (et idéalement copier le dossier de sauvegardes hors du serveur).
6. Mise à jour : `git pull && docker compose up -d --build`.

## Procédure – option 3 (Render / Fly.io + PostgreSQL)

1. Créer une base PostgreSQL managée et récupérer sa chaîne de connexion.
2. Créer un service « Docker » à partir du dépôt GitHub (le `Dockerfile` est à la racine, port 8080).
3. Variables d'environnement :
   - `Database__Provider=Postgres`
   - `ConnectionStrings__Atelier=Host=…;Database=…;Username=…;Password=…;SSL Mode=Require`
   - `Authentication__Google__ClientId=…`, `Authentication__Google__ClientSecret=…`
4. Ajouter l'URL publique du service + `/signin-google` dans la console Google.

## Procédure – option 2 (Azure App Service)

1. Créer une *Web App* Linux, pile **.NET 10** (ou « Conteneur » avec l'image Docker), plan B1.
2. Activer *Always On* et les *Web sockets* (Configuration → Paramètres généraux).
3. Paramètres d'application : `Authentication__Google__ClientId`, `Authentication__Google__ClientSecret`,
   `Database__DataDirectory=/home/data` (dossier persistant d'App Service).
4. Déployer via le *Centre de déploiement* (GitHub Actions généré automatiquement).
