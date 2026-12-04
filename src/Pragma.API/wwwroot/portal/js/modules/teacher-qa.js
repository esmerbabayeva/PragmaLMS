/**
 * Pragma LMS - Teacher Q&A Module (teacher-qa.js)
 * Manages unanswered question filtering, instructor responses, and marking solutions.
 */
(function (root) {
    'use strict';
    root.PragmaModules = root.PragmaModules || {};

    root.PragmaModules.teacherQa = {
        filterUnansweredQuestions(questions) {
            if (!Array.isArray(questions)) return [];
            return questions.filter(q => !q.answers || q.answers.length === 0 || !q.isResolved);
        },

        async answerQuestion(qaId, text) {
            return await window.PragmaApi.post(`lessons/qa/${qaId}/answers`, { text });
        },

        async resolveQuestion(qaId) {
            return await window.PragmaApi.put(`lessons/qa/${qaId}/resolve`, {});
        }
    };
})(typeof self !== 'undefined' ? self : this);
