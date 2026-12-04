/**
 * Pragma LMS - Student course grade book (quiz scores + course completion) (F6)
 */
window.PragmaCourseGrades = function () {
    return {
        courseGrades: [],
        courseGradesLoading: false,
        courseGradesError: '',

        async loadCourseGrades() {
            if (!this.token) return;
            this.courseGradesLoading = true;
            this.courseGradesError = '';
            try {
                const res = await this.apiFetch('/api/student/my-grades/courses');
                if (!res.ok) {
                    this.courseGradesError = this.t('cg_error');
                    return;
                }
                const data = await res.json();
                this.courseGrades = Array.isArray(data) ? data : [];
            } catch (_) {
                this.courseGradesError = this.t('cg_error');
            } finally {
                this.courseGradesLoading = false;
            }
        },

        quizStatusKey(q) {
            if (!q || q.attemptCount === 0) return 'cg_status_not_started';
            return q.isPassed ? 'cg_status_passed' : 'cg_status_failed';
        },

        quizStatusClass(q) {
            if (!q || q.attemptCount === 0) return 'bg-neutral-100 text-neutral-600 dark:bg-neutral-800 dark:text-neutral-300';
            return q.isPassed
                ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/50 dark:text-emerald-300'
                : 'bg-rose-50 text-rose-700 dark:bg-rose-950/50 dark:text-rose-300';
        },

        formatPercent(value) {
            return value === null || value === undefined ? '—' : Number(value).toFixed(1) + '%';
        }
    };
};
