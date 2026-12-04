/**
 * Pragma LMS - Auth Module (auth.js)
 * Manages authentication, token storage, login/logout, and role helpers.
 */
(function (root) {
    'use strict';
    root.PragmaModules = root.PragmaModules || {};

    root.PragmaModules.auth = {
        getAuthData() {
            return {
                token: localStorage.getItem('pragma-token') || '',
                userId: localStorage.getItem('pragma-user-id') || '',
                userEmail: localStorage.getItem('pragma-user-email') || '',
                userFullName: localStorage.getItem('pragma-user-fullname') || '',
                userAvatarUrl: localStorage.getItem('pragma-user-avatar') || '',
                userRoles: JSON.parse(localStorage.getItem('pragma-user-roles') || '[]'),
                loginEmail: '',
                loginPassword: '',
                loginLoading: false
            };
        },

        saveSession(data) {
            const accessToken = data.accessToken || data.token || '';
            localStorage.setItem('pragma-token', accessToken);
            if (data.refreshToken) {
                localStorage.setItem('pragma-refresh-token', data.refreshToken);
            }
            const user = data.user || data;
            localStorage.setItem('pragma-user-id', user.id || user.userId || '');
            localStorage.setItem('pragma-user-email', user.email || '');
            localStorage.setItem('pragma-user-fullname', user.fullName || user.name || '');
            const avatarUrl = user.avatarUrl || user.profilePictureUrl || '';
            if (avatarUrl) {
                localStorage.setItem('pragma-user-avatar', avatarUrl);
            } else {
                localStorage.removeItem('pragma-user-avatar');
            }
            const roles = user.roles || (user.role ? [user.role] : []);
            localStorage.setItem('pragma-user-roles', JSON.stringify(roles));
        },

        clearSession() {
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
        },

        async login(email, password) {
            return await window.PragmaApi.post('auth/login', { email, password });
        },

        async register(firstName, lastName, email, password, role) {
            return await window.PragmaApi.post('auth/register', {
                firstName: firstName.trim(),
                lastName: lastName.trim(),
                email: email.trim(),
                password: password,
                role: role || 'Student'
            });
        }
    };
})(typeof self !== 'undefined' ? self : this);
