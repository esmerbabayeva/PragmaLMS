/**
 * Pragma LMS - Instructor curriculum builder (modules, lessons, drag-and-drop ordering)
 */
window.PragmaCurriculum = function () {
    const LESSON_VIDEO = 1;
    const LESSON_TEXT = 2;
    const emptyModuleForm = () => ({ open: false, id: null, title: '', description: '' });
    const emptyLessonForm = () => ({ open: false, moduleId: null, id: null, title: '', type: LESSON_VIDEO, content: '', videoUrl: '', durationMinutes: 10, isPreview: false, orderIndex: 0, loading: false });

    function isHttpUrl(value) {
        try {
            const u = new URL(String(value || '').trim());
            return u.protocol === 'http:' || u.protocol === 'https:';
        } catch (_) {
            return false;
        }
    }

    function normalizeLessonType(type) {
        return type === LESSON_TEXT || type === 'Markdown' ? LESSON_TEXT : LESSON_VIDEO;
    }

    return {
        curriculumBusy: false,
        moduleForm: emptyModuleForm(),
        lessonForm: emptyLessonForm(),
        curriculumConfirm: null,
        curriculumDrag: null,
        curriculumDragOver: null,

        curriculumModules() {
            return (this.selectedInstructorCourse && this.selectedInstructorCourse.modules) || [];
        },

        curriculumCourseUrl(path) {
            return '/api/courses/' + encodeURIComponent(this.selectedInstructorCourseId) + (path || '');
        },

        async curriculumRequest(url, method, body) {
            const res = await this.apiFetch(url, {
                method,
                headers: body ? { 'Content-Type': 'application/json' } : undefined,
                body: body ? JSON.stringify(body) : undefined
            });
            if (!res.ok) {
                const err = await res.json().catch(() => ({}));
                throw new Error(this.extractProblemMessage(err, this.t('curr_err_generic')));
            }
            return res;
        },

        async runCurriculumAction(action, successKey) {
            if (this.curriculumBusy || !this.selectedInstructorCourseId) return false;
            this.curriculumBusy = true;
            try {
                await action();
                if (successKey) this.showToast(this.t(successKey), 'success');
                return true;
            } catch (e) {
                this.showToast(e.message || this.t('curr_err_generic'), 'error');
                return false;
            } finally {
                this.curriculumBusy = false;
                await this.onSelectedInstructorCourseChange();
            }
        },

        openModuleForm(mod) {
            this.lessonForm = emptyLessonForm();
            this.moduleForm = mod
                ? { open: true, id: mod.id, title: mod.title || '', description: mod.description || '', orderIndex: mod.orderIndex }
                : { ...emptyModuleForm(), open: true };
        },

        closeModuleForm() {
            this.moduleForm = emptyModuleForm();
        },

        async saveModule() {
            const title = (this.moduleForm.title || '').trim();
            if (!title) {
                this.showToast(this.t('curr_err_module_title'), 'error');
                return;
            }
            const form = this.moduleForm;
            const body = {
                title,
                description: (form.description || '').trim() || null,
                orderIndex: form.id ? form.orderIndex : this.curriculumModules().length + 1
            };
            const ok = await this.runCurriculumAction(
                () => form.id
                    ? this.curriculumRequest(this.curriculumCourseUrl('/modules/' + encodeURIComponent(form.id)), 'PUT', body)
                    : this.curriculumRequest(this.curriculumCourseUrl('/modules'), 'POST', body),
                form.id ? 'curr_module_updated' : 'curr_module_created');
            if (ok) this.closeModuleForm();
        },

        async openLessonForm(mod, lesson) {
            this.moduleForm = emptyModuleForm();
            if (!lesson) {
                this.lessonForm = { ...emptyLessonForm(), open: true, moduleId: mod.id, orderIndex: (mod.lessons || []).length + 1 };
                return;
            }
            this.lessonForm = {
                ...emptyLessonForm(),
                open: true,
                loading: true,
                moduleId: mod.id,
                id: lesson.id,
                title: lesson.title || '',
                type: normalizeLessonType(lesson.type),
                durationMinutes: Math.max(1, Math.round((lesson.durationSeconds || 0) / 60)),
                isPreview: Boolean(lesson.isPreview),
                orderIndex: lesson.orderIndex
            };
            try {
                const res = await this.apiFetch('/api/lessons/' + encodeURIComponent(lesson.id));
                if (res.ok && this.lessonForm.id === lesson.id) {
                    const detail = await res.json();
                    this.lessonForm.content = detail.content || '';
                    this.lessonForm.videoUrl = detail.videoUrl || '';
                }
            } catch (_) {
            } finally {
                this.lessonForm.loading = false;
            }
        },

        closeLessonForm() {
            this.lessonForm = emptyLessonForm();
        },

        async saveLesson() {
            const form = this.lessonForm;
            const title = (form.title || '').trim();
            const type = normalizeLessonType(Number(form.type));
            const videoUrl = (form.videoUrl || '').trim();
            const content = (form.content || '').trim();
            if (!title) {
                this.showToast(this.t('curr_err_lesson_title'), 'error');
                return;
            }
            if (type === LESSON_VIDEO && !isHttpUrl(videoUrl)) {
                this.showToast(this.t('curr_err_video_url'), 'error');
                return;
            }
            if (type === LESSON_TEXT && !content) {
                this.showToast(this.t('curr_err_lesson_content'), 'error');
                return;
            }
            const body = {
                title,
                orderIndex: form.orderIndex,
                type,
                content: content || null,
                videoUrl: type === LESSON_VIDEO ? videoUrl : (videoUrl || null),
                durationSeconds: Math.max(0, Math.round(Number(form.durationMinutes) || 0)) * 60,
                isPreview: Boolean(form.isPreview)
            };
            const base = '/modules/' + encodeURIComponent(form.moduleId) + '/lessons';
            const ok = await this.runCurriculumAction(
                () => form.id
                    ? this.curriculumRequest(this.curriculumCourseUrl(base + '/' + encodeURIComponent(form.id)), 'PUT', body)
                    : this.curriculumRequest(this.curriculumCourseUrl(base), 'POST', body),
                form.id ? 'curr_lesson_updated' : 'curr_lesson_created');
            if (ok) this.closeLessonForm();
        },

        askCurriculumDelete(kind, id, moduleId) {
            this.curriculumConfirm = { kind, id, moduleId: moduleId || null };
        },

        isCurriculumConfirm(kind, id) {
            return Boolean(this.curriculumConfirm && this.curriculumConfirm.kind === kind && this.curriculumConfirm.id === id);
        },

        async confirmCurriculumDelete() {
            const c = this.curriculumConfirm;
            if (!c) return;
            const urls = {
                module: () => this.curriculumCourseUrl('/modules/' + encodeURIComponent(c.id)),
                lesson: () => this.curriculumCourseUrl('/modules/' + encodeURIComponent(c.moduleId) + '/lessons/' + encodeURIComponent(c.id)),
                quiz: () => '/api/quizzes/' + encodeURIComponent(c.id)
            };
            const toastKeys = { module: 'curr_module_deleted', lesson: 'curr_lesson_deleted', quiz: 'curr_quiz_deleted' };
            await this.runCurriculumAction(() => this.curriculumRequest(urls[c.kind](), 'DELETE'), toastKeys[c.kind]);
            this.curriculumConfirm = null;
        },

        async openQuizForLesson(lesson) {
            if (!lesson || typeof this.openNewQuizModal !== 'function') return;
            await this.openNewQuizModal();
            this.newQuizForm.courseId = this.selectedInstructorCourseId;
            await this.onQuizCourseChange();
            this.newQuizForm.lessonId = lesson.id;
            this.quizLessonLocked = true;
        },

        async persistModuleOrder(modules) {
            this.selectedInstructorCourse.modules = modules;
            const items = modules.map((m, i) => ({ id: m.id, orderIndex: i + 1 }));
            await this.runCurriculumAction(() => this.curriculumRequest(this.curriculumCourseUrl('/modules/reorder'), 'PUT', { items }), 'curr_order_saved');
        },

        async persistLessonOrder(mod, lessons) {
            mod.lessons = lessons;
            const items = lessons.map((l, i) => ({ id: l.id, orderIndex: i + 1 }));
            await this.runCurriculumAction(() => this.curriculumRequest('/api/modules/' + encodeURIComponent(mod.id) + '/lessons/reorder', 'PUT', { items }), 'curr_order_saved');
        },

        moveItem(list, from, to) {
            if (from < 0 || to < 0 || from >= list.length || to >= list.length || from === to) return null;
            const copy = list.slice();
            const [item] = copy.splice(from, 1);
            copy.splice(to, 0, item);
            return copy;
        },

        async moveModule(index, delta) {
            const next = this.moveItem(this.curriculumModules(), index, index + delta);
            if (next) await this.persistModuleOrder(next);
        },

        async moveLesson(mod, index, delta) {
            const next = this.moveItem(mod.lessons || [], index, index + delta);
            if (next) await this.persistLessonOrder(mod, next);
        },

        onCurriculumDragStart(event, kind, id, moduleId) {
            if (this.curriculumBusy) {
                event.preventDefault();
                return;
            }
            this.curriculumDrag = { kind, id, moduleId: moduleId || null };
            if (event.dataTransfer) {
                event.dataTransfer.effectAllowed = 'move';
                event.dataTransfer.setData('text/plain', id);
            }
            event.stopPropagation();
        },

        onCurriculumDragOver(event, kind, id, moduleId) {
            const d = this.curriculumDrag;
            if (!d || d.kind !== kind || (kind === 'lesson' && d.moduleId !== moduleId)) return;
            event.preventDefault();
            event.stopPropagation();
            this.curriculumDragOver = id;
        },

        onCurriculumDragEnd() {
            this.curriculumDrag = null;
            this.curriculumDragOver = null;
        },

        async onCurriculumDrop(event, kind, targetId, mod) {
            const d = this.curriculumDrag;
            if (!d || d.kind !== kind) return;
            event.preventDefault();
            event.stopPropagation();
            this.onCurriculumDragEnd();
            if (d.id === targetId) return;
            if (kind === 'module') {
                const list = this.curriculumModules();
                const next = this.moveItem(list, list.findIndex(m => m.id === d.id), list.findIndex(m => m.id === targetId));
                if (next) await this.persistModuleOrder(next);
                return;
            }
            if (!mod || d.moduleId !== mod.id) return;
            const lessons = mod.lessons || [];
            const next = this.moveItem(lessons, lessons.findIndex(l => l.id === d.id), lessons.findIndex(l => l.id === targetId));
            if (next) await this.persistLessonOrder(mod, next);
        }
    };
};
