/**
 * Pragma LMS - Course ratings & reviews module (reviews.js)
 */
window.PragmaReviews = function () {
    const emptyForm = () => ({ rating: 0, comment: '' });

    return {
        reviewSummary: null,
        reviews: [],
        reviewsPage: 1,
        reviewsTotalPages: 0,
        reviewsLoading: false,
        reviewsError: '',
        reviewsCourseId: null,
        reviewForm: emptyForm(),
        reviewHover: 0,
        reviewSaving: false,
        reviewConfirmDeleteId: null,

        resetReviews() {
            this.reviewSummary = null;
            this.reviews = [];
            this.reviewsPage = 1;
            this.reviewsTotalPages = 0;
            this.reviewsError = '';
            this.reviewForm = emptyForm();
            this.reviewHover = 0;
            this.reviewConfirmDeleteId = null;
        },

        async loadCourseReviews(courseId) {
            if (!courseId) return;
            this.resetReviews();
            this.reviewsCourseId = courseId;
            this.reviewsLoading = true;
            try {
                const [summaryRes, listRes] = await Promise.all([
                    this.apiFetch('/api/courses/' + encodeURIComponent(courseId) + '/reviews/summary'),
                    this.apiFetch('/api/courses/' + encodeURIComponent(courseId) + '/reviews?page=1&pageSize=5')
                ]);
                if (this.reviewsCourseId !== courseId) return;
                if (!summaryRes.ok || !listRes.ok) {
                    this.reviewsError = this.t('reviews_load_error');
                    return;
                }
                this.applyReviewSummary(await summaryRes.json());
                const page = await listRes.json();
                this.reviews = page.items || [];
                this.reviewsPage = page.pageNumber || 1;
                this.reviewsTotalPages = page.totalPages || 0;
            } catch (_) {
                this.reviewsError = this.t('reviews_load_error');
            } finally {
                this.reviewsLoading = false;
            }
        },

        applyReviewSummary(summary) {
            this.reviewSummary = summary;
            const mine = summary && summary.myReview;
            this.reviewForm = mine ? { rating: mine.rating, comment: mine.comment || '' } : emptyForm();
        },

        async loadMoreReviews() {
            const courseId = this.reviewsCourseId;
            if (!courseId || this.reviewsLoading || this.reviewsPage >= this.reviewsTotalPages) return;
            this.reviewsLoading = true;
            try {
                const res = await this.apiFetch('/api/courses/' + encodeURIComponent(courseId) + '/reviews?page=' + (this.reviewsPage + 1) + '&pageSize=5');
                if (!res.ok) {
                    this.showToast(this.t('reviews_load_error'), 'error');
                    return;
                }
                const page = await res.json();
                this.reviews = [...this.reviews, ...(page.items || [])];
                this.reviewsPage = page.pageNumber || this.reviewsPage + 1;
                this.reviewsTotalPages = page.totalPages || this.reviewsTotalPages;
            } catch (_) {
                this.showToast(this.t('reviews_load_error'), 'error');
            } finally {
                this.reviewsLoading = false;
            }
        },

        async refreshReviewsAfterChange() {
            const courseId = this.reviewsCourseId;
            await this.loadCourseReviews(courseId);
            const avg = this.reviewSummary ? this.reviewSummary.averageRating : 0;
            const count = this.reviewSummary ? this.reviewSummary.reviewCount : 0;
            const patch = c => (c && c.id === courseId ? { ...c, averageRating: avg, reviewCount: count } : c);
            if (Array.isArray(this.allCourses)) this.allCourses = this.allCourses.map(patch);
            if (this.selectedCourseDetails && this.selectedCourseDetails.id === courseId) {
                this.selectedCourseDetails = { ...this.selectedCourseDetails, averageRating: avg, reviewCount: count };
            }
        },

        async saveMyReview() {
            const courseId = this.reviewsCourseId;
            if (!courseId || this.reviewSaving) return;
            const rating = Number(this.reviewForm.rating) || 0;
            if (rating < 1 || rating > 5) {
                this.showToast(this.t('review_err_rating_required'), 'error');
                return;
            }
            this.reviewSaving = true;
            try {
                const res = await this.apiFetch('/api/courses/' + encodeURIComponent(courseId) + '/reviews/my', {
                    method: 'PUT',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ rating, comment: (this.reviewForm.comment || '').trim() })
                });
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    this.showToast(this.extractProblemMessage(err, this.t('review_err_save')), 'error');
                    return;
                }
                this.showToast(this.t('review_saved_toast'), 'success');
                await this.refreshReviewsAfterChange();
            } catch (_) {
                this.showToast(this.t('review_err_save'), 'error');
            } finally {
                this.reviewSaving = false;
            }
        },

        async deleteReview(review) {
            const courseId = this.reviewsCourseId;
            if (!courseId || !review || this.reviewSaving) return;
            const url = review.isMine
                ? '/api/courses/' + encodeURIComponent(courseId) + '/reviews/my'
                : '/api/courses/' + encodeURIComponent(courseId) + '/reviews/' + encodeURIComponent(review.id);
            this.reviewSaving = true;
            try {
                const res = await this.apiFetch(url, { method: 'DELETE' });
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    this.showToast(this.extractProblemMessage(err, this.t('review_err_delete')), 'error');
                    return;
                }
                this.showToast(this.t('review_deleted_toast'), 'success');
                await this.refreshReviewsAfterChange();
            } catch (_) {
                this.showToast(this.t('review_err_delete'), 'error');
            } finally {
                this.reviewSaving = false;
                this.reviewConfirmDeleteId = null;
            }
        },

        canDeleteReview(review) {
            return Boolean(review && (review.isMine || this.isAdmin));
        },

        formatRating(value) {
            const n = Number(value) || 0;
            return n.toFixed(1);
        }
    };
};
