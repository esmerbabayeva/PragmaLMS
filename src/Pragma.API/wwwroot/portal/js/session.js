/**
 * Pragma LMS - client session storage (session.js)
 * Refresh token lives only in the HttpOnly pragma_rt cookie; it is never stored in JS-accessible storage.
 */
(function (root) {
    'use strict';

    const LEGACY_REFRESH_KEY = 'pragma-refresh-token';
    const ACCESS_EXPIRES_KEY = 'pragma-token-expires';
    const REFRESH_EXPIRES_KEY = 'pragma-refresh-expires';
    const REFRESH_LEAD_MS = 60 * 1000;
    const MIN_DELAY_MS = 5 * 1000;
    const MAX_TIMER_MS = 2147483647;
    const LOCAL_KEYS = [
        'pragma-token', 'pragma-user-id', 'pragma-user-email', 'pragma-user-fullname',
        'pragma-user-avatar', 'pragma-user-roles', 'pragma-is-pro',
        'pragma-pro-expires', 'pragma-pro-autorenew',
        ACCESS_EXPIRES_KEY, REFRESH_EXPIRES_KEY, LEGACY_REFRESH_KEY
    ];
    const SESSION_KEYS = ['pragma_token', 'pragma_user_id', 'pragma_user'];
    const QUIZ_DRAFT_PREFIX = 'pragma-quiz-draft-';

    localStorage.removeItem(LEGACY_REFRESH_KEY);

    function storeExpiry(key, value) {
        const time = value ? Date.parse(value) : NaN;
        if (Number.isFinite(time)) localStorage.setItem(key, String(time));
    }

    function readExpiry(key) {
        const time = Number(localStorage.getItem(key));
        return Number.isFinite(time) && time > 0 ? time : null;
    }

    function saveTokens(data) {
        if (!data || !data.accessToken) return;
        localStorage.setItem('pragma-token', data.accessToken);
        sessionStorage.setItem('pragma_token', data.accessToken);
        storeExpiry(ACCESS_EXPIRES_KEY, data.expiresUtc);
        storeExpiry(REFRESH_EXPIRES_KEY, data.refreshTokenExpiresUtc);
    }

    function save(data, fallbackEmail) {
        const user = (data && data.user) || {};
        clearQuizDrafts(user.id);
        const avatar = user.avatarUrl || user.profilePictureUrl || '';
        saveTokens(data);
        localStorage.setItem('pragma-user-id', user.id || '');
        localStorage.setItem('pragma-user-email', user.email || fallbackEmail || '');
        localStorage.setItem('pragma-user-fullname', user.fullName || '');
        localStorage.setItem('pragma-user-roles', JSON.stringify(user.roles || []));
        const isProActive = !!(user.proExpiresAtUtc ? Date.parse(user.proExpiresAtUtc) > Date.now() : user.isPro);
        localStorage.setItem('pragma-is-pro', isProActive ? 'true' : 'false');
        if (user.proExpiresAtUtc) {
            localStorage.setItem('pragma-pro-expires', user.proExpiresAtUtc);
        } else {
            localStorage.removeItem('pragma-pro-expires');
        }
        localStorage.setItem('pragma-pro-autorenew', (isProActive && user.autoRenew) ? 'true' : 'false');
        if (avatar) {
            localStorage.setItem('pragma-user-avatar', avatar);
        } else {
            localStorage.removeItem('pragma-user-avatar');
        }
        sessionStorage.setItem('pragma_user_id', user.id || '');
        sessionStorage.setItem('pragma_user', JSON.stringify(user));
    }

    function nextRefreshDelayMs(now = Date.now()) {
        const accessExpires = readExpiry(ACCESS_EXPIRES_KEY);
        const refreshExpires = readExpiry(REFRESH_EXPIRES_KEY);
        if (!refreshExpires || refreshExpires <= now) return null;
        const due = Math.min(refreshExpires, accessExpires || refreshExpires) - REFRESH_LEAD_MS;
        return Math.min(MAX_TIMER_MS, Math.max(MIN_DELAY_MS, due - now));
    }

    function freshStoredAccessToken(now = Date.now()) {
        const token = localStorage.getItem('pragma-token');
        const accessExpires = readExpiry(ACCESS_EXPIRES_KEY);
        if (!token || !accessExpires || accessExpires - REFRESH_LEAD_MS <= now) return null;
        return token;
    }

    async function withRefreshLock(task) {
        if (root.navigator && root.navigator.locks && root.navigator.locks.request) {
            return await root.navigator.locks.request('pragma-token-refresh', task);
        }
        return await task();
    }

    function quizDraftKey(userId, key) {
        return userId && key ? `${QUIZ_DRAFT_PREFIX}${userId}-${key}` : null;
    }

    function clearQuizDrafts(keepUserId) {
        const keep = keepUserId ? `${QUIZ_DRAFT_PREFIX}${keepUserId}-` : null;
        for (let i = sessionStorage.length - 1; i >= 0; i--) {
            const k = sessionStorage.key(i);
            if (k && k.startsWith(QUIZ_DRAFT_PREFIX) && !(keep && k.startsWith(keep))) sessionStorage.removeItem(k);
        }
    }

    function clear() {
        LOCAL_KEYS.forEach(k => localStorage.removeItem(k));
        SESSION_KEYS.forEach(k => sessionStorage.removeItem(k));
    }

    async function redirectAdminToPanel() {
        clear();
        await fetch('/api/v1/auth/logout', { method: 'POST', credentials: 'include' }).catch(() => null);
        const cfg = await fetch('/api/config').then(r => (r.ok ? r.json() : {})).catch(() => ({}));
        const base = (cfg.adminPanelUrl || 'http://localhost:5089').replace(/\/+$/, '');
        window.location.replace(`${base}/Account/Login`);
    }

    function portalUrlFor(user) {
        const roles = user.roles || [];
        if (roles.includes('Instructor')) {
            return user.isPendingInstructorApproval
                ? '/portal/index.html?view=instructor&pending=1'
                : '/portal/index.html?view=instructor';
        }
        if (roles.includes('Teacher')) return '/portal/index.html?view=teacher';
        return '/portal/index.html?view=dashboard';
    }

    async function completeLogin(data) {
        const user = (data && data.user) || {};
        if ((user.roles || []).includes('Admin')) {
            await redirectAdminToPanel();
            return;
        }
        save(data);
        window.location.href = portalUrlFor(user);
    }

    root.PragmaSession = { save, saveTokens, nextRefreshDelayMs, freshStoredAccessToken, withRefreshLock, quizDraftKey, clearQuizDrafts, clear, completeLogin };
})(window);
