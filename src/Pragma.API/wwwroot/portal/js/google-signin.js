(function () {
    const GOOGLE_LOGO =
        '<svg class="w-5 h-5 shrink-0" viewBox="0 0 48 48" aria-hidden="true">' +
        '<path fill="#FFC107" d="M43.6 20.5H42V20H24v8h11.3C33.7 32.7 29.2 36 24 36c-6.6 0-12-5.4-12-12s5.4-12 12-12c3.1 0 5.8 1.2 7.9 3.1l5.7-5.7C34 6.1 29.3 4 24 4 12.9 4 4 12.9 4 24s8.9 20 20 20 20-8.9 20-20c0-1.3-.1-2.4-.4-3.5z"/>' +
        '<path fill="#FF3D00" d="M6.3 14.7l6.6 4.8C14.7 15.1 19 12 24 12c3.1 0 5.8 1.2 7.9 3.1l5.7-5.7C34 6.1 29.3 4 24 4 16.3 4 9.7 8.3 6.3 14.7z"/>' +
        '<path fill="#4CAF50" d="M24 44c5.2 0 9.9-2 13.4-5.2l-6.2-5.2C29.2 35.1 26.7 36 24 36c-5.2 0-9.6-3.3-11.3-7.9l-6.5 5C9.5 39.6 16.2 44 24 44z"/>' +
        '<path fill="#1976D2" d="M43.6 20.5H42V20H24v8h11.3c-.8 2.2-2.2 4.2-4.1 5.6l6.2 5.2C37 39.2 44 34 44 24c0-1.3-.1-2.4-.4-3.5z"/>' +
        '</svg>';

    let clientIdPromise;

    function loadClientId() {
        clientIdPromise ??= fetch('/api/config')
            .then(r => (r.ok ? r.json() : {}))
            .then(cfg => cfg.googleClientId || null)
            .catch(() => null);
        return clientIdPromise;
    }

    function waitForGsi(timeoutMs) {
        return new Promise(resolve => {
            const started = Date.now();
            (function poll() {
                if (window.google?.accounts?.oauth2) return resolve(true);
                if (Date.now() - started > timeoutMs) return resolve(false);
                setTimeout(poll, 100);
            })();
        });
    }

    function hideSection(container) {
        (container.parentElement || container).style.display = 'none';
    }

    function renderButton(container, label) {
        container.innerHTML =
            '<button type="button" class="w-full flex items-center justify-center gap-3 px-4 py-3 rounded-xl border ' +
            'border-neutral-300 dark:border-neutral-700 bg-white dark:bg-neutral-900 text-sm font-semibold ' +
            'text-neutral-800 dark:text-neutral-100 hover:bg-neutral-50 dark:hover:bg-neutral-800 ' +
            'focus:outline-none focus:ring-2 focus:ring-indigo-500 transition disabled:opacity-60 disabled:cursor-wait">' +
            GOOGLE_LOGO + '<span></span></button>';
        const button = container.querySelector('button');
        button.querySelector('span').textContent = label;
        return button;
    }

    async function mount(containerId, options) {
        const container = document.getElementById(containerId);
        if (!container) return null;

        const [clientId, gsiReady] = await Promise.all([loadClientId(), waitForGsi(8000)]);
        if (!clientId || !gsiReady) {
            hideSection(container);
            return null;
        }

        const button = renderButton(container, options.label);
        const tokenClient = google.accounts.oauth2.initTokenClient({
            client_id: clientId,
            scope: 'openid email profile',
            prompt: 'select_account',
            callback: async (response) => {
                if (response?.access_token) {
                    try {
                        await options.onCredential({ accessToken: response.access_token });
                    } finally {
                        button.disabled = false;
                    }
                } else {
                    button.disabled = false;
                    options.onError?.(response?.error);
                }
            },
            error_callback: (error) => {
                button.disabled = false;
                if (error?.type !== 'popup_closed') options.onError?.(error?.type);
            }
        });

        button.addEventListener('click', () => {
            button.disabled = true;
            try {
                tokenClient.requestAccessToken();
            } catch (err) {
                button.disabled = false;
                options.onError?.(err?.message);
            }
        });

        return {
            setLabel(text) {
                const labelEl = button.querySelector('span');
                if (labelEl) labelEl.textContent = text;
            }
        };
    }

    window.PragmaGoogleSignIn = { mount };
})();
