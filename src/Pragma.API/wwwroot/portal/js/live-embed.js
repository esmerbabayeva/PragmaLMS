/**
 * Pragma LMS - shared JaaS (8x8) live room embed (live-embed.js)
 * The JaaS JWT is signed on the server; this module only receives the signed token.
 */
(function (root) {
    'use strict';

    const IFRAME_ALLOW = 'camera; microphone; fullscreen; display-capture; autoplay';
    const DEFAULT_DOMAIN = '8x8.vc';
    const scriptLoads = new Map();
    const mounted = new WeakMap();

    function isJaas(data) {
        return !!(data && data.provider === 'JaaS' && data.token && data.roomName && data.appId);
    }

    function safeUrl(url) {
        try {
            const parsed = new URL(url, root.location.href);
            return parsed.protocol === 'https:' || parsed.protocol === 'http:' ? parsed.href : '';
        } catch (_) {
            return '';
        }
    }

    function loadExternalApi(domain, appId) {
        if (root.JitsiMeetExternalAPI) return Promise.resolve();
        const src = `https://${domain}/${encodeURIComponent(appId)}/external_api.js`;
        if (!scriptLoads.has(src)) {
            const promise = new Promise((resolve, reject) => {
                const script = document.createElement('script');
                script.src = src;
                script.async = true;
                script.onload = () => resolve();
                script.onerror = () => {
                    scriptLoads.delete(src);
                    script.remove();
                    reject(new Error('Jitsi External API load failed'));
                };
                document.head.appendChild(script);
            });
            scriptLoads.set(src, promise);
        }
        return scriptLoads.get(src);
    }

    function ensureIframePermissions(api) {
        const iframe = api.getIFrame && api.getIFrame();
        if (!iframe) return;
        iframe.setAttribute('allowfullscreen', 'true');
        const current = (iframe.getAttribute('allow') || '').split(';').map(p => p.trim()).filter(Boolean);
        const missing = IFRAME_ALLOW.split(';').map(p => p.trim()).filter(p => !current.includes(p));
        if (missing.length === 0) return;
        iframe.setAttribute('allow', current.concat(missing).join('; '));
        const src = iframe.src;
        iframe.src = src;
    }

    function dispose(container) {
        if (!container) return;
        const api = mounted.get(container);
        mounted.delete(container);
        if (api) {
            try { api.dispose(); } catch (_) { }
        }
        container.innerHTML = '';
    }

    async function mount(container, data, options) {
        const opts = options || {};
        if (!container) throw new Error('Live room container not found');
        dispose(container);

        const domain = data.domain || DEFAULT_DOMAIN;
        await loadExternalApi(domain, data.appId);
        if (!root.JitsiMeetExternalAPI) throw new Error('Jitsi External API load failed');

        const api = new root.JitsiMeetExternalAPI(domain, {
            roomName: data.roomName,
            jwt: data.token,
            parentNode: container,
            width: '100%',
            height: '100%',
            userInfo: opts.displayName ? { displayName: opts.displayName } : undefined,
            configOverwrite: { prejoinPageEnabled: false }
        });
        ensureIframePermissions(api);
        mounted.set(container, api);

        if (typeof opts.onLeave === 'function') {
            let left = false;
            const leave = () => {
                if (left || mounted.get(container) !== api) return;
                left = true;
                opts.onLeave();
            };
            api.addListener('videoConferenceLeft', leave);
            api.addListener('readyToClose', leave);
        }
        return api;
    }

    root.PragmaLiveEmbed = { IFRAME_ALLOW, isJaas, safeUrl, mount, dispose };
})(window);
