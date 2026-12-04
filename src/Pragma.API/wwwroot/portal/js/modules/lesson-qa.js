/**
 * Pragma LMS - Student lesson Q&A tab (questions, answers, video timestamps)
 */
window.PragmaLessonQa = function () {
    const emptyForm = () => ({ title: '', content: '', attachTime: true });

    return {
        qaQuestions: [],
        qaLoading: false,
        qaError: '',
        qaLessonId: null,
        qaForm: emptyForm(),
        qaSubmitting: false,
        qaReplies: {},

        async loadLessonQuestions(lessonId) {
            if (!lessonId || !this.token) return;
            this.qaLessonId = lessonId;
            this.qaLoading = true;
            this.qaError = '';
            try {
                const res = await this.apiFetch('/api/v1/lessons/' + encodeURIComponent(lessonId) + '/questions?page=1&pageSize=50');
                if (this.qaLessonId !== lessonId) return;
                if (!res.ok) {
                    this.qaQuestions = [];
                    this.qaError = this.t('qa_load_error');
                    return;
                }
                const page = await res.json();
                this.qaQuestions = Array.isArray(page && page.items) ? page.items : [];
            } catch (_) {
                this.qaError = this.t('qa_load_error');
            } finally {
                if (this.qaLessonId === lessonId) this.qaLoading = false;
            }
        },

        currentVideoSecond() {
            try {
                const player = this._ytPlayer;
                const sec = player && typeof player.getCurrentTime === 'function' ? player.getCurrentTime() : 0;
                return Number.isFinite(sec) ? Math.floor(sec) : 0;
            } catch (_) {
                return 0;
            }
        },

        formatQaTime(seconds) {
            const s = Math.max(0, Number(seconds) || 0);
            return String(Math.floor(s / 60)).padStart(2, '0') + ':' + String(s % 60).padStart(2, '0');
        },

        seekToQaTime(seconds) {
            try {
                if (this._ytPlayer && typeof this._ytPlayer.seekTo === 'function') {
                    this._ytPlayer.seekTo(Number(seconds) || 0, true);
                }
            } catch (_) {}
        },

        async askLessonQuestion() {
            const lessonId = this.activeLesson && this.activeLesson.id;
            const title = (this.qaForm.title || '').trim();
            const content = (this.qaForm.content || '').trim();
            if (!lessonId || this.qaSubmitting) return;
            if (!title || !content) {
                this.showToast(this.t('qa_err_required'), 'error');
                return;
            }
            const position = this.qaForm.attachTime && this.activeLesson.videoUrl && this.videoPlayerReady ? this.currentVideoSecond() : null;
            this.qaSubmitting = true;
            try {
                const res = await this.apiFetch('/api/v1/lessons/' + encodeURIComponent(lessonId) + '/questions', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ title, content, positionSeconds: position })
                });
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    this.showToast(this.extractProblemMessage(err, this.t('qa_load_error')), 'error');
                    return;
                }
                this.qaForm = emptyForm();
                this.showToast(this.t('qa_asked_toast'), 'success');
                await this.loadLessonQuestions(lessonId);
            } catch (_) {
                this.showToast(this.t('lbl_generic_error'), 'error');
            } finally {
                this.qaSubmitting = false;
            }
        },

        async replyToQuestion(question) {
            const text = ((this.qaReplies[question.id]) || '').trim();
            if (!text || this.qaSubmitting) return;
            this.qaSubmitting = true;
            try {
                const res = await this.apiFetch('/api/v1/questions/' + encodeURIComponent(question.id) + '/answers', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ content: text })
                });
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    this.showToast(this.extractProblemMessage(err, this.t('lbl_generic_error')), 'error');
                    return;
                }
                this.qaReplies = { ...this.qaReplies, [question.id]: '' };
                this.showToast(this.t('qa_replied_toast'), 'success');
                await this.loadLessonQuestions(question.lessonId);
            } catch (_) {
                this.showToast(this.t('lbl_generic_error'), 'error');
            } finally {
                this.qaSubmitting = false;
            }
        }
    };
};
