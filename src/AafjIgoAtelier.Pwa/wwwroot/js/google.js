// Pont entre l'application Blazor et les bibliothèques Google du navigateur :
// Google Identity Services (connexion / jeton OAuth) et Google Picker (autorisation de la feuille).
window.igoGoogle = (() => {
    const scripts = {};
    let clientJeton = null;
    let enAttente = null;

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

    function terminer(fn) {
        const p = enAttente;
        enAttente = null;
        if (p) fn(p);
    }

    async function init(clientId, portees) {
        await charger('https://accounts.google.com/gsi/client');
        clientJeton = google.accounts.oauth2.initTokenClient({
            client_id: clientId,
            scope: portees,
            callback: r => terminer(p => r.error
                ? p.reject(new Error(r.error_description || r.error))
                : p.resolve(JSON.stringify({ jeton: r.access_token, expireDans: Number(r.expires_in || 3600), portees: r.scope || '' }))),
            error_callback: e => terminer(p => p.reject(new Error(
                e.type === 'popup_closed' ? 'Connexion annulée.'
                    : e.type === 'popup_failed_to_open' ? 'La fenêtre de connexion Google a été bloquée : autorisez les fenêtres pop-up pour ce site.'
                        : (e.message || e.type || 'Erreur de connexion Google.')))),
        });
    }

    // Doit être appelé suite à un clic (sinon la fenêtre Google est bloquée par le navigateur).
    function demanderJeton(indiceEmail, invite) {
        if (!clientJeton) return Promise.reject(new Error('Connexion Google non initialisée.'));
        return new Promise((resolve, reject) => {
            enAttente = { resolve, reject };
            const options = { prompt: invite || '' };
            if (indiceEmail) options.login_hint = indiceEmail;
            clientJeton.requestAccessToken(options);
        });
    }

    function revoquer(jeton) {
        return new Promise(ok => {
            try { google.accounts.oauth2.revoke(jeton, () => ok()); } catch { ok(); }
        });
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

    return { init, demanderJeton, revoquer, choisirFeuille, stocker, lire };
})();
