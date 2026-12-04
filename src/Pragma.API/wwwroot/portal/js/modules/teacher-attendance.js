/**
 * Pragma LMS - Teacher Attendance Module (teacher-attendance.js)
 * Handles cohort attendance sheets, calendar date selection, 7-day edit window enforcement,
 * "Attend All" (Hamısını İştirak et) bulk action, and submission to api/cohorts/{id}/attendance.
 */
(function (root) {
    'use strict';
    root.PragmaModules = root.PragmaModules || {};

    root.PragmaModules.teacherAttendance = {
        async loadCohortAttendanceSheets(cohortId) {
            return await window.PragmaApi.get(`cohorts/${cohortId}/attendance`);
        },

        async loadCohortAttendanceSummary(cohortId) {
            return await window.PragmaApi.get(`cohorts/${cohortId}/attendance/summary`);
        },

        isAttendanceWindowExpired(dateString, isAdmin = false) {
            if (isAdmin) return false;
            if (!dateString) return false;
            try {
                const lessonDate = new Date(dateString);
                const now = new Date();
                const diffTime = Math.abs(now.setHours(0,0,0,0) - lessonDate.setHours(0,0,0,0));
                const diffDays = Math.ceil(diffTime / (1000 * 60 * 60 * 24));
                return diffDays > 7;
            } catch {
                return false;
            }
        },

        createAttendAllEntries(students) {
            if (!Array.isArray(students)) return [];
            return students
                .filter(s => s.status !== 'Dropped')
                .map(s => ({
                    studentId: s.studentId,
                    status: 1 // Present
                }));
        },

        async saveBulkAttendance(cohortId, dateString, entries) {
            return await window.PragmaApi.post(`cohorts/${cohortId}/attendance`, {
                date: dateString,
                entries
            });
        }
    };
})(typeof self !== 'undefined' ? self : this);
