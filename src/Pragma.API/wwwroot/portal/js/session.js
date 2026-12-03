/**
 * Pragma LMS - client session storage (session.js)
 * Refresh token lives only in the HttpOnly pragma_rt cookie; it is never stored in JS-accessible storage.
 */
(function (root) {
    'use strict';

    const LEGACY_REFRESH_KEY = 'pragma-refresh-token';
    const LOCAL_KEYS = [
        'pragma-token', 'pragma-user-id', 'pragma-user-email', 'pragma-user-fullname',
        'pragma-user-avatar', 'pragma-user-roles', 'pragma-is-pro', LEGACY_REFRESH_KEY
    ];
    const SESSION_KEYS = ['pragma_token', 'pragma_user_id', 'pragma_user'];

    localStorage.removeItem(LEGACY_REFRESH_KEY);

    function saveAccessToken(accessToken) {
        if (!accessToken) return;
        localStorage.setItem('pragma-token', accessToken);
        sessionStorage.setItem('pragma_token', accessToken);
    }

    function save(data, fallbackEmail) {
        const user = (data && data.user) || {};
        const avatar = user.avatarUrl || user.profilePictureUrl || '';
        saveAccessToken(data && data.accessToken);
        localStorage.setItem('pragma-user-id', user.id || '');
        localStorage.setItem('pragma-user-email', user.email || fallbackEmail || '');
        localStorage.setItem('pragma-user-fullname', user.fullName || '');
        localStorage.setItem('pragma-user-roles', JSON.stringify(user.roles || []));
        localStorage.setItem('pragma-is-pro', user.isPro ? 'true' : 'false');
        if (avatar) {
            localStorage.setItem('pragma-user-avatar', avatar);
        } else {
            localStorage.removeItem('pragma-user-avatar');
        }
        sessionStorage.setItem('pragma_user_id', user.id || '');
        sessionStorage.setItem('pragma_user', JSON.stringify(user));
    }

    function clear() {
        LOCAL_KEYS.forEach(k => localStorage.removeItem(k));
        SESSION_KEYS.forEach(k => sessionStorage.removeItem(k));
    }

    root.PragmaSession = { save, saveAccessToken, clear };
})(window);
