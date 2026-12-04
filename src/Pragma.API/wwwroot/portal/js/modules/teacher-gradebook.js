/**
 * Pragma LMS - Teacher Gradebook Module (teacher-gradebook.js)
 * Manages academic scoring (mini-project, final exam), feedback persistence,
 * final submission review, deadline configuration, and ClosedXML Excel export.
 */
(function (root) {
    'use strict';
    root.PragmaModules = root.PragmaModules || {};

    root.PragmaModules.teacherGradebook = {
        async saveStudentGrade(cohortId, studentId, componentType, score, feedback = '') {
            const isFinal = componentType === 'final';
            const payload = {
                groupId: cohortId,
                studentId,
                absentCount: null,
                lateCount: null,
                miniProjectGrade: isFinal ? null : (score !== '' ? parseFloat(score) : null),
                finalGrade: isFinal ? (score !== '' ? parseFloat(score) : null) : null,
                teacherFeedback: feedback || ''
            };
            return await window.PragmaApi.post('teacher/grades', payload);
        },

        async saveFinalDeadline(cohortId, date, isEndOfDay = true, time = '23:59') {
            const payload = {
                date,
                isEndOfDay,
                time: isEndOfDay ? null : (time || '23:59')
            };
            return await window.PragmaApi.put(`cohorts/${cohortId}/final-deadline`, payload);
        },

        async clearFinalDeadline(cohortId) {
            return await window.PragmaApi.put(`cohorts/${cohortId}/final-deadline`, {
                date: null,
                isEndOfDay: true,
                time: null
            });
        },

        async exportGroupExcel(cohortId) {
            return await window.PragmaApi.downloadBlob(
                `teacher/groups/${cohortId}/export-excel`,
                `Pragma_Cohort_${cohortId.substring(0, 8)}_Gradebook.xlsx`
            );
        }
    };
})(typeof self !== 'undefined' ? self : this);
