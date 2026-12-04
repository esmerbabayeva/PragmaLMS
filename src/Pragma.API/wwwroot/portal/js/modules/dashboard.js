/**
 * Pragma LMS - Dashboard & Notifications Module (dashboard.js)
 * Handles course loading, announcements feed, and 60-second notification polling with document.visibilityState support.
 */
(function (root) {
    'use strict';
    root.PragmaModules = root.PragmaModules || {};

    let notificationPollTimer = null;

    root.PragmaModules.dashboard = {
        async loadEnrolledCourses() {
            try {
                return await window.PragmaApi.get('enrollments/my');
            } catch (err) {
                console.error('[Dashboard] Error loading enrolled courses:', err);
                return [];
            }
        },

        async loadAnnouncements(cohortId = null) {
            try {
                const url = cohortId ? `announcements?cohortId=${cohortId}` : 'announcements';
                return await window.PragmaApi.get(url);
            } catch (err) {
                console.error('[Dashboard] Error loading announcements:', err);
                return [];
            }
        },

        async loadNotifications(pageNumber = 1, pageSize = 20) {
            try {
                return await window.PragmaApi.get(`v1/notifications?page=${pageNumber}&pageSize=${pageSize}`);
            } catch (err) {
                console.error('[Dashboard] Error loading notifications:', err);
                return { items: [], totalCount: 0 };
            }
        },

        async getUnreadNotificationCount() {
            try {
                const res = await window.PragmaApi.get('v1/notifications/unread-count');
                return typeof res === 'number' ? res : (res && res.count !== undefined ? res.count : 0);
            } catch (err) {
                return 0;
            }
        },

        async markNotificationRead(id) {
            try {
                return await window.PragmaApi.post(`v1/notifications/${id}/read`, {});
            } catch (err) {
                console.error('[Dashboard] Error marking notification read:', err);
                return false;
            }
        },

        async markAllNotificationsRead() {
            try {
                return await window.PragmaApi.post('v1/notifications/read-all', {});
            } catch (err) {
                console.error('[Dashboard] Error marking all notifications read:', err);
                return false;
            }
        },

        startNotificationPolling(callback) {
            this.stopNotificationPolling();
            if (typeof window === 'undefined') return;

            const poll = async () => {
                if (document.visibilityState === 'hidden') {
                    // Tab is hidden, skip polling to save resources
                    return;
                }
                const count = await this.getUnreadNotificationCount();
                if (typeof callback === 'function') {
                    callback(count);
                }
            };

            // Immediate initial check
            poll();

            // Poll every 60 seconds
            notificationPollTimer = setInterval(poll, 60000);

            // Wakeup on tab visibility change
            document.addEventListener('visibilitychange', () => {
                if (document.visibilityState === 'visible') {
                    poll();
                }
            });
        },

        stopNotificationPolling() {
            if (notificationPollTimer) {
                clearInterval(notificationPollTimer);
                notificationPollTimer = null;
            }
        }
    };
})(typeof self !== 'undefined' ? self : this);
