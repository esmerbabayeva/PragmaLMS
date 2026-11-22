/**
 * Pragma LMS - Video Player & Learning Progress Module (player.js)
 * Manages video playback tracking (throttled every 5s), 90% auto-completion,
 * timestamped notes, and in-lesson Q&A interactions.
 */
(function (root) {
    'use strict';
    root.PragmaModules = root.PragmaModules || {};

    let lastProgressUpdate = 0;

    root.PragmaModules.player = {
        async trackProgressThrottled(lessonId, currentTimeSeconds, durationSeconds, onCompletedCallback) {
            const now = Date.now();
            if (now - lastProgressUpdate < 5000) {
                return; // Throttle to 5 seconds
            }
            lastProgressUpdate = now;

            const isCompleted = durationSeconds > 0 && (currentTimeSeconds / durationSeconds) >= 0.90;
            try {
                const res = await window.PragmaApi.post(`progress/lessons/${lessonId}`, {
                    lastPositionSeconds: Math.floor(currentTimeSeconds),
                    isCompleted
                });
                if (isCompleted && typeof onCompletedCallback === 'function') {
                    onCompletedCallback(res);
                }
            } catch (err) {
                console.warn('[Player] Progress update failed:', err.message);
            }
        },

        async loadNotes(lessonId) {
            try {
                return await window.PragmaApi.get(`notes?lessonId=${lessonId}`);
            } catch (err) {
                console.error('[Player] Failed to load notes:', err);
                return [];
            }
        },

        async addNote(lessonId, text, positionSeconds = 0) {
            return await window.PragmaApi.post('notes', {
                lessonId,
                text,
                positionSeconds: Math.floor(positionSeconds)
            });
        },

        async deleteNote(noteId) {
            return await window.PragmaApi.delete(`notes/${noteId}`);
        },

        async loadLessonQa(lessonId) {
            try {
                return await window.PragmaApi.get(`lessons/${lessonId}/qa`);
            } catch (err) {
                console.error('[Player] Failed to load lesson Q&A:', err);
                return [];
            }
        },

        async askQuestion(lessonId, text, title = null, positionSeconds = null) {
            return await window.PragmaApi.post(`lessons/${lessonId}/qa`, {
                title: title || (text.length > 50 ? text.substring(0, 47) + '...' : text),
                text,
                positionSeconds: positionSeconds !== null ? Math.floor(positionSeconds) : null
            });
        },

        async answerQuestion(qaId, text) {
            return await window.PragmaApi.post(`lessons/qa/${qaId}/answers`, { text });
        },

        async resolveQuestion(qaId) {
            return await window.PragmaApi.put(`lessons/qa/${qaId}/resolve`, {});
        }
    };
})(typeof self !== 'undefined' ? self : this);
