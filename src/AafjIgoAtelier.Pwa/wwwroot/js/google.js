// Pont entre l'application Blazor et Google, côté navigateur.
//
// Connexion : redirection en pleine page vers Google (OAuth 2.0 pour applications web côté client).
// L'application cède sa place aux écrans Google, puis Google revient sur l'adresse de l'application
// avec le jeton dans l'URL (#access_token=…). Ce retour est lu par le script de index.html avant le
// démarrage de Blazor. Contrairement à une fenêtre pop-up, cela fonctionne aussi sur téléphone,
// même si le navigateur recharge la page pendant la connexion.
//
// Sélection de la feuille : Google Picker (portée drive.file).
window.igoGoogle = (() => {
    const scripts = {};
    const CLE_ETAT = 'igo.oauth.etat';
    const CLE_RETOUR = 'igo.oauth.retour';

    function charger(src) {
        return scripts[src] ??= new Promise((ok, ko) => {
            const s = document.createElement('script');
            s.src = src;
            s.async = true;
            s.onload = () => ok();
            s.onerror = () => { delete scripts[src]; ko(new Error('Impossible de charger ' + src + ' (connexion internet ?)')); };
            document.head.appendChild(s);
        });
    }

    function adresseApplication() {
        // Adresse de base de l'application (ex. https://veterini.github.io/aafj-igo-atelier/).
        // Elle doit figurer telle quelle dans les « URI de redirection autorisés » de l'identifiant client.
        return document.querySelector('base').href;
    }

    function aleatoire() {
        const octets = new Uint8Array(16);
        crypto.getRandomValues(octets);
        return Array.from(octets, o => o.toString(16).padStart(2, '0')).join('');
    }

    // Quitte l'application pour les écrans de connexion Google.
    function redirigerVersGoogle(clientId, portees, indiceEmail, invite) {
        const base = adresseApplication();
        const etat = aleatoire();
        // Page à retrouver au retour (ex. « seances/3 »).
        const retour = location.href.startsWith(base) ? location.href.substring(base.length).split('#')[0] : '';
        sessionStorage.setItem(CLE_ETAT, etat);
        sessionStorage.setItem(CLE_RETOUR, retour);

        const p = new URLSearchParams({
            client_id: clientId,
            redirect_uri: base,
            response_type: 'token',
            scope: portees,
            include_granted_scopes: 'true',
            state: etat,
        });
        if (invite) p.set('prompt', invite);
        if (indiceEmail) p.set('login_hint', indiceEmail);
        location.assign('https://accounts.google.com/o/oauth2/v2/auth?' + p.toString());
    }

    async function revoquer(jeton) {
        try {
            await fetch('https://oauth2.googleapis.com/revoke?token=' + encodeURIComponent(jeton), {
                method: 'POST',
                headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            });
        } catch { /* hors ligne : le jeton expirera de lui-même */ }
    }

    // Ouvre le sélecteur Google Drive, pré-positionné sur la feuille de l'atelier.
    // Choisir la feuille donne à l'application l'accès à ce seul fichier (portée drive.file).
    async function choisirFeuille(jeton, cleApi, numeroProjet, idFeuille) {
        await charger('https://apis.google.com/js/api.js');
        await new Promise((ok, ko) => gapi.load('picker', { callback: ok, onerror: () => ko(new Error('Sélecteur Google indisponible.')) }));
        return new Promise(resolve => {
            const vue = new google.picker.DocsView(google.picker.ViewId.SPREADSHEETS)
                .setMode(google.picker.DocsViewMode.LIST)
                .setIncludeFolders(false);
            if (idFeuille && typeof vue.setFileIds === 'function') vue.setFileIds(idFeuille);
            const picker = new google.picker.PickerBuilder()
                .addView(vue)
                .setOAuthToken(jeton)
                .setDeveloperKey(cleApi)
                .setAppId(numeroProjet)
                .setLocale('fr')
                .setTitle("Sélectionnez la feuille de l'atelier Igo")
                .setCallback(d => {
                    if (d.action === google.picker.Action.PICKED) resolve(d.docs[0].id);
                    else if (d.action === google.picker.Action.CANCEL) resolve(null);
                })
                .build();
            picker.setVisible(true);
        });
    }

    function stocker(cle, valeur, durable) {
        try {
            const s = durable ? localStorage : sessionStorage;
            if (valeur === null || valeur === undefined) s.removeItem(cle); else s.setItem(cle, valeur);
        } catch { /* stockage indisponible (navigation privée) */ }
    }

    function lire(cle, durable) {
        try { return (durable ? localStorage : sessionStorage).getItem(cle); } catch { return null; }
    }

    // Langue : choix enregistré sur cet appareil, sinon celle du navigateur.
    function langue() {
        return lire('igo.langue', true) || navigator.language || 'fr';
    }

    function definirLangueDocument(code) {
        document.documentElement.lang = code;
    }

    return { redirigerVersGoogle, revoquer, choisirFeuille, stocker, lire, langue, definirLangueDocument };
})();
