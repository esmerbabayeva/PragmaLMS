/**
 * Pragma LMS - Student quiz attempt history in the player quiz tab
 */
window.PragmaQuizHistory = function () {
    return {
        quizHistory: [],
        quizHistoryLoading: false,

        async loadQuizHistory(quizId) {
            this.quizHistory = [];
            if (!quizId || !this.token || !this.isStudent) return;
            this.quizHistoryLoading = true;
            try {
                const res = await this.apiFetch('/api/quizzes/' + encodeURIComponent(quizId) + '/my-attempts');
                if (res.ok) {
                    const items = await res.json();
                    this.quizHistory = (Array.isArray(items) ? items : []).slice().sort((a, b) => b.attemptNumber - a.attemptNumber);
                }
            } catch (_) {
            } finally {
                this.quizHistoryLoading = false;
            }
        },

        bestQuizScore() {
            return this.quizHistory.reduce((best, a) => Math.max(best, Number(a.scorePercentage) || 0), 0);
        }
    };
};
