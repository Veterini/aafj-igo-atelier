# Mise en service (version sans serveur)

L'application est un site statique (PWA). Elle parle directement aux API Google depuis le téléphone
ou l'ordinateur de chaque responsable. Il faut donc :

1. un **projet Google Cloud** (identifiant client OAuth, clé d'API) ;
2. la **feuille Google** de l'atelier, partagée avec les responsables ;
3. un **hébergement statique** : GitHub Pages, gratuit, déjà prévu dans la CI.

Tout se fait avec le compte de l'association **aafj.igo@gmail.com**, qui est propriétaire de la feuille et administrateur de l'application.

Comptez une vingtaine de minutes.

---

## 1. Projet Google Cloud

Connecté avec **aafj.igo@gmail.com** sur <https://console.cloud.google.com/> :

1. **Créer un projet**, par exemple « Atelier Igo AAFJ ». Notez son **numéro de projet** (tableau de bord du projet, « Numéro du projet »).
2. **API et services → Bibliothèque** : activer
   - **Google Sheets API**
   - **Google Drive API**
   - **Google Picker API**
3. **API et services → Écran de consentement OAuth** (« Google Auth Platform ») :
   - Type d'utilisateur : **Externe**
   - Nom de l'application : « Atelier Igo AAFJ », e-mail d'assistance : aafj.igo@gmail.com
   - **Accès aux données / portées** : ajouter uniquement `openid`, `.../auth/userinfo.email`, `.../auth/userinfo.profile`
     et `.../auth/drive.file`. Ce sont des portées **non sensibles** : Google n'exige pas de procédure de validation.
   - **Audience** : cliquer sur **Publier l'application** (passer en production). Sinon, seuls les « utilisateurs test » listés pourront se connecter.
4. **API et services → Identifiants → Créer des identifiants → ID client OAuth** :
   - Type : **Application Web**
   - **Origines JavaScript autorisées** :
     - `https://veterini.github.io` (GitHub Pages)
     - `http://localhost:5098` (développement)
   - **URI de redirection autorisés**. La connexion se fait par redirection en pleine page : Google revient
     sur l'adresse exacte de l'application, barre oblique finale comprise.
     - `https://veterini.github.io/aafj-igo-atelier/`
     - `http://localhost:5098/`
   - Notez l'**ID client** (`….apps.googleusercontent.com`).
5. **Identifiants → Créer des identifiants → Clé API** (utilisée par le sélecteur de fichiers Google) :
   - **Restrictions relatives aux applications** : *Sites Web (référents HTTP)* → `https://veterini.github.io/*` et `http://localhost:5098/*`
   - **Restrictions relatives aux API** : *Google Picker API* uniquement.

## 2. Configuration de l'application

Modifier `src/AafjIgoAtelier.Pwa/wwwroot/appsettings.json` :

```json
"Google": {
  "ClientId": "123456789-xxxx.apps.googleusercontent.com",
  "ApiKey": "AIza…",
  "NumeroProjet": "123456789",
  "SpreadsheetId": "1ziK7VkIJaJ6eovMsrDeyM1gKLkRx4c7M6X9-hQ4W650",
  "ModeAcces": "drive.file"
},
"Acces": { "Administrateurs": [ "aafj.igo@gmail.com" ] }
```

Ces valeurs ne sont **pas secrètes** : elles sont visibles par tout navigateur qui charge l'application.
La protection repose sur les origines autorisées, les restrictions de la clé et le partage de la feuille.

## 3. La feuille Google

- La feuille <https://docs.google.com/spreadsheets/d/1ziK7VkIJaJ6eovMsrDeyM1gKLkRx4c7M6X9-hQ4W650/edit> doit appartenir à **aafj.igo@gmail.com**.
- **Partage** : elle contient les noms et classes d'élèves mineurs (données personnelles, RGPD).
  - Dans *Partager → Accès général*, choisir **Limité** (et non « Tous les utilisateurs disposant du lien »).
  - Ajouter chaque responsable en **Éditeur**, ou en **Lecteur** pour une consultation seule. C'est aussi possible depuis l'application (*Administration → Droits d'accès*).
  - Dans *Partager → ⚙*, décocher **« Les éditeurs peuvent modifier les autorisations et partager »** pour que seul l'administrateur gère les accès.
- **Structure** : rien à préparer. À la première connexion d'un éditeur, l'application propose **« Préparer la feuille »**,
  qui crée les onglets `Eleves`, `Seances`, `Presences`, `Parties` et `Classement` avec leurs en-têtes. Les onglets existants ne sont pas modifiés.

## 4. Publication sur GitHub Pages

1. Sur GitHub : *Settings → Pages → Build and deployment → Source* : **GitHub Actions**.
2. *Settings → Environments → github-pages → Deployment branches* : autoriser `serverless_igo`.
   Par défaut seule la branche `main` peut publier. Vous pouvez aussi fusionner la branche dans `main`.
3. Relancer la CI (*Actions → CI et publication → Run workflow*). L'application est alors en ligne sur
   **<https://veterini.github.io/aafj-igo-atelier/>**.

## 5. Première connexion

1. Ouvrir l'adresse ci-dessus, **Se connecter avec Google** avec aafj.igo@gmail.com.
2. **Sélectionner la feuille de l'atelier** dans la fenêtre Google. Cette étape n'a lieu qu'une fois par compte : c'est ce qui donne
   à l'application l'accès à ce seul fichier, avec la portée `drive.file`.
3. **Préparer la feuille**, puis inscrire les élèves (*Administration*).
4. Sur téléphone : menu du navigateur → **« Ajouter à l'écran d'accueil »** (Android : « Installer l'application »).

## Notes

- **Session** : le jeton Google dure une heure. Ensuite, un bandeau propose de se reconnecter en un clic.
- **Connexion par redirection** : le bouton de connexion quitte l'application pour les écrans Google, puis Google ramène
  sur la page de départ. Cela fonctionne aussi sur téléphone, où les fenêtres pop-up sont peu fiables.
  En cas d'erreur `redirect_uri_mismatch`, vérifiez les URI de redirection ci-dessus.
- **Mode `spreadsheets`** (facultatif) : avec `"ModeAcces": "spreadsheets"`, il n'y a plus d'étape de sélection de la feuille.
  En contrepartie, la portée demandée est *sensible* et Google impose une procédure de validation de l'application. Déconseillé.
- **Développement local** : `dotnet run --project src/AafjIgoAtelier.Pwa`, puis <http://localhost:5098>.
