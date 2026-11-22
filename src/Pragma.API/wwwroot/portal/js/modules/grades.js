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

        formatCountdown(deadlineUtcStr) {
            if (!deadlineUtcStr) return null;
            try {
                const deadline = new Date(deadlineUtcStr);
                const now = new Date();
                const diffMs = deadline.getTime() - now.getTime();
                if (diffMs <= 0) {
                    return { expired: true, text: 'Müddət bitib' };
                }
                const totalSeconds = Math.floor(diffMs / 1000);
                const days = Math.floor(totalSeconds / 86400);
                const hours = Math.floor((totalSeconds % 86400) / 3600);
                const minutes = Math.floor((totalSeconds % 3600) / 60);
                const seconds = totalSeconds % 60;

                let text = '';
                if (days > 0) {
                    text = `${days} gün ${hours} saat ${minutes} dəq`;
                } else if (hours > 0) {
                    text = `${hours} saat ${minutes} dəq ${seconds} san`;
                } else {
                    text = `${minutes} dəq ${seconds} san`;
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
