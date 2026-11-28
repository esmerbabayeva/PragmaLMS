/**
 * Pragma LMS - Student Grades & Academic Status Module (grades.js)
 * Handles academic score breakdown (30/30/40 weights), provisional calculations,
 * absence limits, and final submission countdown timer.
 */
(function (root) {
    'use strict';
    root.PragmaModules = root.PragmaModules || {};

    root.PragmaModules.grades = {
        async loadCohortGradeDetails(cohortId) {
            return await window.PragmaApi.get(`cohorts/${cohortId}/student-grades/me`);
        },

        async submitFinalProject(cohortId, url) {
            return await window.PragmaApi.put(`cohorts/${cohortId}/final-submission`, { url });
        },

        formatCountdown(deadlineUtcStr, lang) {
            if (!deadlineUtcStr) return null;
            const l = (lang || (typeof localStorage !== 'undefined' && localStorage.getItem('pragma-lang')) || 'az').toLowerCase();
            try {
                const deadline = new Date(deadlineUtcStr);
                const now = new Date();
                const diffMs = deadline.getTime() - now.getTime();
                if (diffMs <= 0) {
                    const expiredText = l === 'ru' ? 'Срок истёк' : (l === 'en' ? 'Expired' : 'Müddət bitib');
                    return { expired: true, text: expiredText };
                }
                const totalSeconds = Math.floor(diffMs / 1000);
                const days = Math.floor(totalSeconds / 86400);
                const hours = Math.floor((totalSeconds % 86400) / 3600);
                const minutes = Math.floor((totalSeconds % 3600) / 60);
                const seconds = totalSeconds % 60;

                const uDay = l === 'ru' ? 'д' : (l === 'en' ? 'd' : 'gün');
                const uHour = l === 'ru' ? 'ч' : (l === 'en' ? 'h' : 'saat');
                const uMin = l === 'ru' ? 'мин' : (l === 'en' ? 'm' : 'dəq');
                const uSec = l === 'ru' ? 'сек' : (l === 'en' ? 's' : 'san');

                let text = '';
                if (days > 0) {
                    text = `${days} ${uDay} ${hours} ${uHour} ${minutes} ${uMin}`;
                } else if (hours > 0) {
                    text = `${hours} ${uHour} ${minutes} ${uMin} ${seconds} ${uSec}`;
                } else {
                    text = `${minutes} ${uMin} ${seconds} ${uSec}`;
                }

                return {
                    expired: false,
                    days,
                    hours,
                    minutes,
                    seconds,
                    text
                };
            } catch {
                return null;
            }
        },

        isSafeUrl(urlString) {
            if (!urlString || typeof urlString !== 'string') return false;
            const trimmed = urlString.trim().toLowerCase();
            return trimmed.startsWith('http://') || trimmed.startsWith('https://');
        }
    };
})(typeof self !== 'undefined' ? self : this);
