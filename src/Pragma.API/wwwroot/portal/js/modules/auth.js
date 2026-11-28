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
            localStorage.setItem('pragma-token', data.token);
            localStorage.setItem('pragma-user-id', data.id || data.userId || '');
            localStorage.setItem('pragma-user-email', data.email || '');
            localStorage.setItem('pragma-user-fullname', data.fullName || data.name || '');
            const avatarUrl = data.avatarUrl || data.profilePictureUrl || '';
            if (avatarUrl) {
                localStorage.setItem('pragma-user-avatar', avatarUrl);
            } else {
                localStorage.removeItem('pragma-user-avatar');
            }
            const roles = data.roles || (data.role ? [data.role] : []);
            localStorage.setItem('pragma-user-roles', JSON.stringify(roles));
        },

        clearSession() {
            localStorage.removeItem('pragma-token');
            localStorage.removeItem('pragma-user-id');
            localStorage.removeItem('pragma-user-email');
            localStorage.removeItem('pragma-user-fullname');
            localStorage.removeItem('pragma-user-avatar');
            localStorage.removeItem('pragma-user-roles');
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
