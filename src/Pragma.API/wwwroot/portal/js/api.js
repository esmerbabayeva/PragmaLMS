/**
 * Pragma LMS - Unified API Client (api.js)
 * Handles Bearer token injection, RFC 7807 ProblemDetails error handling,
 * GET retry & timeout, and authenticated blob downloads.
 */
(function (root, factory) {
    if (typeof define === 'function' && define.amd) {
        define([], factory);
    } else if (typeof module === 'object' && module.exports) {
        module.exports = factory();
    } else {
        root.PragmaApi = factory();
    }
}(typeof self !== 'undefined' ? self : this, function () {
    'use strict';

    const DEFAULT_TIMEOUT_MS = 15000;
    let refreshPromise = null;

    function getToken() {
        return localStorage.getItem('pragma-token') || '';
    }

    function getRefreshToken() {
        return localStorage.getItem('pragma-refresh-token') || '';
    }

    function getLang() {
        return localStorage.getItem('pragma-lang') || 'az';
    }

    function isAuthEndpoint(url) {
        const lower = (url || '').toLowerCase();
        return lower.includes('/auth/login') ||
               lower.includes('/auth/register') ||
               lower.includes('/auth/google') ||
               lower.includes('/auth/passwordless/') ||
               lower.includes('/auth/refresh');
    }

    async function tryRefreshToken() {
        if (refreshPromise) return await refreshPromise;

        refreshPromise = (async () => {
            try {
                const rt = getRefreshToken();
                const res = await fetch('/api/v1/auth/refresh', {
                    method: 'POST',
                    credentials: 'include',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ refreshToken: rt || null })
                });
                if (!res.ok) return null;
                const data = await res.json().catch(() => null);
                if (!data || !data.accessToken) return null;

                localStorage.setItem('pragma-token', data.accessToken);
                sessionStorage.setItem('pragma_token', data.accessToken);
                if (data.refreshToken) {
                    localStorage.setItem('pragma-refresh-token', data.refreshToken);
                }
                return data.accessToken;
            } catch {
                return null;
            } finally {
                refreshPromise = null;
            }
        })();

        return await refreshPromise;
    }

    function handleUnauthorized() {
        localStorage.removeItem('pragma-token');
        localStorage.removeItem('pragma-refresh-token');
        localStorage.removeItem('pragma-user-id');
        localStorage.removeItem('pragma-user-email');
        localStorage.removeItem('pragma-user-fullname');
        localStorage.removeItem('pragma-user-avatar');
        localStorage.removeItem('pragma-user-roles');
        localStorage.removeItem('pragma-is-pro');
        sessionStorage.removeItem('pragma_token');
        sessionStorage.removeItem('pragma_user_id');
        sessionStorage.removeItem('pragma_user');
        if (typeof window !== 'undefined') {
            window.dispatchEvent(new CustomEvent('pragma:unauthorized'));
        }
    }

    async function parseErrorResponse(response) {
        let problem = null;
        try {
            problem = await response.json();
        } catch {
            const text = await response.text().catch(() => '');
            problem = { detail: text || response.statusText };
        }
        return {
            status: response.status,
            title: problem.title || 'Xəta baş verdi',
            detail: problem.detail || problem.title || response.statusText || 'Bilinməyən xəta',
            errors: problem.errors || null,
            traceId: problem.traceId || (problem.extensions && problem.extensions.traceId) || null
        };
    }

    async function fetchWithTimeout(url, options = {}, timeoutMs = DEFAULT_TIMEOUT_MS) {
        const controller = new AbortController();
        const id = setTimeout(() => controller.abort(), timeoutMs);
        try {
            const response = await fetch(url, {
                ...options,
                signal: controller.signal
            });
            clearTimeout(id);
            return response;
        } catch (error) {
            clearTimeout(id);
            throw error;
        }
    }

    async function request(endpoint, options = {}, retryCount = 1) {
        const url = endpoint.startsWith('http') || endpoint.startsWith('/') ? endpoint : `/api/${endpoint}`;
        const headers = {
            'Accept-Language': getLang(),
            ...(options.headers || {})
        };

        const token = getToken();
        if (token && !headers['Authorization']) {
            headers['Authorization'] = `Bearer ${token}`;
        }

        if (options.body && typeof options.body === 'object' && !(options.body instanceof FormData)) {
            headers['Content-Type'] = 'application/json';
            options.body = JSON.stringify(options.body);
        }

        options.headers = headers;

        try {
            const res = await fetchWithTimeout(url, options, options.timeout || DEFAULT_TIMEOUT_MS);

            if (res.status === 401) {
                if (!isAuthEndpoint(url) && !options._retried) {
                    const newToken = await tryRefreshToken();
                    if (newToken) {
                        const retryHeaders = {
                            ...headers,
                            Authorization: `Bearer ${newToken}`
                        };
                        return await request(endpoint, { ...options, headers: retryHeaders, _retried: true }, retryCount);
                    }
                    handleUnauthorized();
                    const err = await parseErrorResponse(res);
                    const error = new Error(err.detail || 'Sessiyanızın vaxtı bitib. Zəhmət olmasa yenidən daxil olun.');
                    error.status = 401;
                    error.problemDetails = err;
                    throw error;
                }

                if (!isAuthEndpoint(url)) {
                    handleUnauthorized();
                }
                const err = await parseErrorResponse(res);
                const error = new Error(err.detail || (isAuthEndpoint(url) ? 'Email və ya şifrə yanlışdır.' : 'Sessiyanızın vaxtı bitib. Zəhmət olmasa yenidən daxil olun.'));
                error.status = 401;
                error.problemDetails = err;
                throw error;
            }

            if (!res.ok) {
                const err = await parseErrorResponse(res);
                const error = new Error(err.detail);
                error.status = res.status;
                error.problemDetails = err;
                throw error;
            }

            // Status 204 No Content
            if (res.status === 204) {
                return null;
            }

            const contentType = res.headers.get('content-type') || '';
            if (contentType.includes('application/json')) {
                return await res.json();
            }
            return await res.text();
        } catch (err) {
            // Retry for GET requests on network failures
            const method = (options.method || 'GET').toUpperCase();
            if (method === 'GET' && retryCount > 0 && err.name !== 'AbortError' && err.status !== 401 && err.status !== 403 && err.status !== 404) {
                return await request(endpoint, options, retryCount - 1);
            }
            throw err;
        }
    }

    async function downloadBlob(url, fallbackFileName = 'download.bin', _retried = false) {
        const fullUrl = url.startsWith('http') || url.startsWith('/') ? url : `/api/${url}`;
        const headers = {
            'Accept-Language': getLang()
        };
        const token = getToken();
        if (token) {
            headers['Authorization'] = `Bearer ${token}`;
        }

        const res = await fetch(fullUrl, { headers });
        if (res.status === 401) {
            if (!_retried) {
                const newToken = await tryRefreshToken();
                if (newToken) {
                    return await downloadBlob(url, fallbackFileName, true);
                }
            }
            handleUnauthorized();
            throw new Error('Sessiyanızın vaxtı bitib.');
        }
        if (!res.ok) {
            const err = await parseErrorResponse(res);
            throw new Error(err.detail || 'Faylı endirmək mümkün olmadı.');
        }

        let fileName = fallbackFileName;
        const disposition = res.headers.get('Content-Disposition');
        if (disposition && disposition.indexOf('filename=') !== -1) {
            const matches = /filename[^;=\n]*=((['"]).*?\2|[^;\n]*)/.exec(disposition);
            if (matches != null && matches[1]) {
                fileName = matches[1].replace(/['"]/g, '');
            }
        }

        const blob = await res.blob();
        const blobUrl = window.URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = blobUrl;
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        a.remove();
        setTimeout(() => window.URL.revokeObjectURL(blobUrl), 1500);
        return true;
    }

    function safeUrl(u) {
        if (!u || typeof u !== 'string') return '#';
        const trimmed = u.trim();
        const lower = trimmed.toLowerCase();
        if (lower.startsWith('javascript:') || lower.startsWith('data:') || lower.startsWith('vbscript:') || /[\u0000-\u001F\u007F-\u009F]/.test(trimmed)) {
            return '#';
        }
        if (lower.startsWith('http://') || lower.startsWith('https://') || trimmed.startsWith('/')) {
            return trimmed;
        }
        return '#';
    }

    return {
        get: (url, options = {}) => request(url, { ...options, method: 'GET' }),
        post: (url, body, options = {}) => request(url, { ...options, method: 'POST', body }),
        put: (url, body, options = {}) => request(url, { ...options, method: 'PUT', body }),
        delete: (url, options = {}) => request(url, { ...options, method: 'DELETE' }),
        downloadBlob,
        safeUrl,
        getToken,
        getLang
    };
}));
