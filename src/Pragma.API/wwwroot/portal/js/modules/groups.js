/**
 * Pragma LMS - Groups & Instant Live Classroom Module (groups.js)
 */
window.PragmaGroups = function () {
    const GROUP_GRADIENTS = [
        'linear-gradient(135deg, #2563eb 0%, #4f46e5 100%)',
        'linear-gradient(135deg, #059669 0%, #0d9488 100%)',
        'linear-gradient(135deg, #e11d48 0%, #db2777 100%)',
        'linear-gradient(135deg, #7c3aed 0%, #9333ea 100%)',
        'linear-gradient(135deg, #ea580c 0%, #d97706 100%)',
        'linear-gradient(135deg, #0284c7 0%, #0891b2 100%)',
        'linear-gradient(135deg, #4f46e5 0%, #7c3aed 100%)',
        'linear-gradient(135deg, #0f766e 0%, #15803d 100%)'
    ];

    // Keep external Jitsi instance outside Alpine reactive proxy so dispose() works reliably.
    let jitsiApi = null;

    function resolveLiveError(ctx, res, err) {
        const code = (err && (err.code || err.errorCode || err.title)) || '';
        const detail = (err && err.detail) || '';
        if (code === 'LiveSession.TeacherNotJoined' || detail.includes('TeacherNotJoined')) {
            return ctx.t('err_teacher_not_joined');
        }
        if (code === 'LiveSession.Ended' || detail.includes('LiveSession.Ended')) {
            return ctx.t('err_live_ended');
        }
        if (code === 'LiveSession.Cancelled' || detail.includes('LiveSession.Cancelled')) {
            return ctx.t('err_live_cancelled');
        }
        if (code === 'LiveSession.AlreadyLiveInCohort' || detail.includes('AlreadyLiveInCohort') || (res && res.status === 409)) {
            return ctx.t('err_already_live');
        }
        if (res && res.status === 403) {
            return ctx.extractProblemMessage(err, ctx.t('group_not_found'));
        }
        return ctx.extractProblemMessage(err, ctx.t('lbl_generic_error'));
    }

    return {
        // State
        groups: [],
        groupsLoading: false,
        groupsError: '',
        group: null,
        groupLoading: false,
        groupError: '',
        groupTab: 'stream',
        groupAnnouncements: [],
        groupAnnouncementsLoading: false,
        liveStatus: { isLive: false, sessionId: null, startedAtUtc: null, teacherName: null },
        inCall: false,
        callBusy: false,
        callError: '',
        callSessionId: null,
        liveSessionCohortLocked: false,
        _groupPollTimer: null,
        _groupHeartbeatTimer: null,

        async loadGroups() {
            if (!this.token) return;
            this.groupsLoading = true;
            this.groupsError = '';
            try {
                const res = await this.apiFetch('/api/groups/my');
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    const msg = resolveLiveError(this, res, err);
                    this.groupsError = msg;
                    this.showToast(msg, 'error');
                    return;
                }
                this.groups = await res.json();
            } catch (e) {
                const msg = e.message || this.t('lbl_generic_error');
                this.groupsError = msg;
                this.showToast(msg, 'error');
            } finally {
                this.groupsLoading = false;
            }
        },

        async openGroup(id) {
            if (!this.token || !id) return;
            this.stopGroupPolling();
            this.stopHeartbeat();
            this.groupLoading = true;
            this.groupError = '';
            this.callError = '';
            this.groupAnnouncements = [];
            try {
                const res = await this.apiFetch('/api/groups/' + encodeURIComponent(id));
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    const msg = res.status === 403 || res.status === 404
                        ? this.t('group_not_found')
                        : resolveLiveError(this, res, err);
                    this.groupError = msg;
                    this.group = null;
                    this.showToast(msg, 'error');
                    return;
                }
                const data = await res.json();
                this.group = data;
                this.groupTab = 'stream';
                this.liveStatus = data && data.liveStatus
                    ? { ...data.liveStatus }
                    : { isLive: false, sessionId: null, startedAtUtc: null, teacherName: null };
                this.startGroupPolling();
                await this.loadGroupAnnouncements();
            } catch (e) {
                const msg = e.message || this.t('lbl_generic_error');
                this.groupError = msg;
                this.group = null;
                this.showToast(msg, 'error');
            } finally {
                this.groupLoading = false;
            }
        },

        async refreshGroup() {
            if (!this.token || !this.group || !this.group.cohortId) return;
            try {
                const res = await this.apiFetch('/api/groups/' + encodeURIComponent(this.group.cohortId));
                if (res.ok) {
                    const data = await res.json();
                    this.group = data;
                    if (data && data.liveStatus) {
                        this.liveStatus = { ...data.liveStatus };
                    }
                }
            } catch (_) {}
        },

        async loadGroupAnnouncements() {
            if (!this.token || !this.group || !this.group.cohortId) return;
            this.groupAnnouncementsLoading = true;
            try {
                const res = await this.apiFetch('/api/v1/announcements?cohortId=' + encodeURIComponent(this.group.cohortId) + '&page=1&pageSize=20');
                if (res.ok) {
                    const data = await res.json();
                    const items = Array.isArray(data && data.items) ? data.items.slice() : (Array.isArray(data) ? data.slice() : []);
                    items.sort((a, b) => Number(Boolean(b && b.isPinned)) - Number(Boolean(a && a.isPinned)));
                    this.groupAnnouncements = items;
                }
            } catch (e) {
                console.error('Qrup elanları yüklənmədi', e);
            } finally {
                this.groupAnnouncementsLoading = false;
            }
        },

        closeGroup() {
            if (this.inCall) {
                if (!window.confirm(this.t('group_leave_confirm'))) {
                    return false;
                }
                this.leaveGroupCall();
            }
            this.stopGroupPolling();
            this.stopHeartbeat();
            this.group = null;
            this.groupError = '';
            this.callError = '';
            this.groupAnnouncements = [];
            this.liveStatus = { isLive: false, sessionId: null, startedAtUtc: null, teacherName: null };
            return true;
        },

        setGroupTab(tab) {
            this.groupTab = tab || 'stream';
        },

        groupGradient(seed) {
            const idx = Math.abs(Number(seed) || 0) % GROUP_GRADIENTS.length;
            return GROUP_GRADIENTS[idx];
        },

        groupInitials(name) {
            const words = String(name || '').trim().split(/\s+/).filter(Boolean);
            if (words.length === 0) return 'GR';
            if (words.length === 1) return words[0].slice(0, 2).toUpperCase();
            return (words[0][0] + words[1][0]).toUpperCase();
        },

        canStartNowGroup() {
            return Boolean(this.isTeacher || this.isInstructor || this.isAdmin);
        },

        canJoinGroupCall() {
            if (this.canStartNowGroup()) return true;
            return Boolean(this.liveStatus && this.liveStatus.isLive);
        },

        openCreateSessionForGroup() {
            if (!this.group || !this.group.cohortId) return;
            if (Array.isArray(this.teacherGroups) && !this.teacherGroups.some(g => g.id === this.group.cohortId)) {
                this.teacherGroups = [...this.teacherGroups, { id: this.group.cohortId, name: this.group.name }];
            }
            if (typeof this.openCreateLiveSessionModal === 'function') {
                this.openCreateLiveSessionModal();
            }
            if (this.newLiveSession) {
                this.newLiveSession.cohortId = this.group.cohortId;
            }
            this.liveSessionCohortLocked = true;
        },

        async startGroupCall() {
            if (!this.group || !this.canStartNowGroup() || this.callBusy) return;
            this.callBusy = true;
            this.callError = '';
            try {
                const res = await this.apiFetch('/api/live-sessions/groups/' + encodeURIComponent(this.group.cohortId) + '/start-now', {
                    method: 'POST'
                });
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    const msg = resolveLiveError(this, res, err);
                    this.callError = msg;
                    this.showToast(msg, 'error');
                    return;
                }
                const data = await res.json();
                this.liveStatus = {
                    isLive: true,
                    sessionId: data.sessionId || (this.liveStatus && this.liveStatus.sessionId) || null,
                    startedAtUtc: (this.liveStatus && this.liveStatus.startedAtUtc) || new Date().toISOString(),
                    teacherName: this.userFullName || (this.liveStatus && this.liveStatus.teacherName) || null
                };
                await this.mountGroupCall(data);
                if (data.sessionId) {
                    this.startHeartbeat(data.sessionId);
                }
            } catch (e) {
                const msg = e.message || this.t('lbl_generic_error');
                this.callError = msg;
                this.showToast(msg, 'error');
            } finally {
                this.callBusy = false;
            }
        },

        async startScheduledGroupSession(sessionId) {
            if (!this.group || !this.canStartNowGroup() || !sessionId || this.callBusy) return;
            this.callBusy = true;
            this.callError = '';
            try {
                const startRes = await this.apiFetch('/api/live-sessions/' + encodeURIComponent(sessionId) + '/start', {
                    method: 'POST'
                });
                if (!startRes.ok) {
                    const err = await startRes.json().catch(() => ({}));
                    const msg = resolveLiveError(this, startRes, err);
                    this.callError = msg;
                    this.showToast(msg, 'error');
                    if (startRes.status === 409 && this.group && this.group.cohortId) {
                        const statusRes = await this.apiFetch('/api/live-sessions/groups/' + encodeURIComponent(this.group.cohortId) + '/live-status').catch(() => null);
                        if (statusRes && statusRes.ok) {
                            this.liveStatus = await statusRes.json();
                        }
                    }
                    return;
                }

                const joinRes = await this.apiFetch('/api/live-sessions/' + encodeURIComponent(sessionId) + '/join', {
                    method: 'POST'
                });
                if (!joinRes.ok) {
                    const err = await joinRes.json().catch(() => ({}));
                    const msg = resolveLiveError(this, joinRes, err);
                    this.callError = msg;
                    this.showToast(msg, 'error');
                    return;
                }

                const data = await joinRes.json();
                const activeId = data.sessionId || sessionId;
                this.liveStatus = {
                    isLive: true,
                    sessionId: activeId,
                    startedAtUtc: new Date().toISOString(),
                    teacherName: this.userFullName || (this.liveStatus && this.liveStatus.teacherName) || null
                };
                await this.mountGroupCall(data);
                if (activeId) {
                    this.startHeartbeat(activeId);
                }

                const refreshRes = await this.apiFetch('/api/groups/' + encodeURIComponent(this.group.cohortId)).catch(() => null);
                if (refreshRes && refreshRes.ok) {
                    this.group = await refreshRes.json();
                }
            } catch (e) {
                const msg = e.message || this.t('lbl_generic_error');
                this.callError = msg;
                this.showToast(msg, 'error');
            } finally {
                this.callBusy = false;
            }
        },

        async joinGroupCall() {
            if (!this.group || this.callBusy) return;
            const sessionId = this.liveStatus && this.liveStatus.sessionId;
            if (!sessionId) {
                const msg = this.t('err_teacher_not_joined');
                this.callError = msg;
                this.showToast(msg, 'error');
                return;
            }
            this.callBusy = true;
            this.callError = '';
            try {
                const res = await this.apiFetch('/api/live-sessions/' + encodeURIComponent(sessionId) + '/join', {
                    method: 'POST'
                });
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    const msg = resolveLiveError(this, res, err);
                    this.callError = msg;
                    this.showToast(msg, 'error');
                    return;
                }
                const data = await res.json();
                await this.mountGroupCall(data);
            } catch (e) {
                const msg = e.message || this.t('lbl_generic_error');
                this.callError = msg;
                this.showToast(msg, 'error');
            } finally {
                this.callBusy = false;
            }
        },

        async mountGroupCall(data) {
            if (jitsiApi) {
                try { jitsiApi.dispose(); } catch (_) {}
                jitsiApi = null;
            }

            this.inCall = true;
            this.callSessionId = (data && data.sessionId) || (this.liveStatus && this.liveStatus.sessionId) || null;

            if (data && data.provider === 'JaaS') {
                if (typeof this.loadJaasExternalApi === 'function') {
                    await this.loadJaasExternalApi(data.appId);
                } else if (!window.JitsiMeetExternalAPI) {
                    await new Promise((resolve, reject) => {
                        const existing = document.querySelector('script[data-jaas-external-api]');
                        if (existing) {
                            existing.addEventListener('load', () => resolve());
                            existing.addEventListener('error', () => reject(new Error('Jitsi External API load failed')));
                            return;
                        }
                        const script = document.createElement('script');
                        script.src = 'https://8x8.vc/' + encodeURIComponent(data.appId) + '/external_api.js';
                        script.async = true;
                        script.dataset.jaasExternalApi = 'true';
                        script.onload = () => resolve();
                        script.onerror = () => reject(new Error('Jitsi External API load failed'));
                        document.head.appendChild(script);
                    });
                }

                if (typeof this.$nextTick === 'function') {
                    await this.$nextTick();
                }

                const parentNode = document.getElementById('group-call-container');
                if (!parentNode || !window.JitsiMeetExternalAPI) return;

                parentNode.innerHTML = '';
                jitsiApi = new window.JitsiMeetExternalAPI('8x8.vc', {
                    roomName: data.roomName,
                    jwt: data.token,
                    parentNode: parentNode,
                    width: '100%',
                    height: '100%'
                });
                jitsiApi.addListener('videoConferenceLeft', () => {
                    this.inCall = false;
                    this.stopHeartbeat();
                });
            } else if (data && data.meetingUrl) {
                window.open(data.meetingUrl, '_blank');
            }
        },

        leaveGroupCall() {
            if (jitsiApi) {
                try { jitsiApi.dispose(); } catch (_) {}
                jitsiApi = null;
            }
            const container = document.getElementById('group-call-container');
            if (container) {
                container.innerHTML = '';
            }
            this.inCall = false;
            this.callSessionId = null;
            // Stopping teacher heartbeat does not end the session immediately; the backend auto-ends stale sessions after 120s without heartbeat.
            this.stopHeartbeat();
        },

        async endGroupCall() {
            if (!this.canStartNowGroup() || this.callBusy) return;
            const sessionId = this.callSessionId || (this.liveStatus && this.liveStatus.sessionId);
            if (!sessionId) return;
            if (!window.confirm(this.t('group_end_confirm'))) return;
            this.callBusy = true;
            try {
                const res = await this.apiFetch('/api/live-sessions/' + encodeURIComponent(sessionId) + '/end', {
                    method: 'POST'
                });
                this.leaveGroupCall();
                if (res.ok) {
                    this.liveStatus = { isLive: false, sessionId: null, startedAtUtc: null, teacherName: null };
                    this.showToast(this.t('group_live_ended_toast'), 'success');
                    await this.refreshGroup();
                } else {
                    const err = await res.json().catch(() => ({}));
                    this.showToast(this.extractProblemMessage(err, this.t('lbl_generic_error')), 'error');
                }
            } catch (e) {
                this.leaveGroupCall();
                this.showToast(e.message || this.t('lbl_generic_error'), 'error');
            } finally {
                this.callBusy = false;
            }
        },

        toggleGroupCallFullscreen() {
            const el = document.getElementById('group-call-wrapper') || document.getElementById('group-call-container');
            if (!el) return;
            try {
                if (document.fullscreenElement) {
                    document.exitFullscreen().catch(() => {});
                } else if (el.requestFullscreen) {
                    el.requestFullscreen().catch(() => {});
                }
            } catch (_) {}
        },

        startGroupPolling() {
            this.stopGroupPolling();
            this._groupPollTimer = setInterval(async () => {
                if (document.visibilityState !== 'visible') return;
                if (!this.group || !this.group.cohortId || !this.token) return;
                try {
                    const res = await this.apiFetch('/api/live-sessions/groups/' + encodeURIComponent(this.group.cohortId) + '/live-status');
                    if (!res.ok) return;
                    const nextStatus = await res.json();
                    const wasLive = Boolean(this.liveStatus && this.liveStatus.isLive);
                    const nowLive = Boolean(nextStatus && nextStatus.isLive);
                    this.liveStatus = nextStatus || { isLive: false, sessionId: null, startedAtUtc: null, teacherName: null };

                    if (!this.canStartNowGroup()) {
                        if (wasLive && !nowLive) {
                            if (this.inCall) {
                                this.leaveGroupCall();
                            }
                            this.showToast(this.t('group_live_ended_toast'), 'info');
                        } else if (!wasLive && nowLive) {
                            this.showToast(this.t('group_live_started_toast'), 'info');
                        }
                    }
                } catch (_) {}
            }, 15000);
        },

        stopGroupPolling() {
            if (this._groupPollTimer) {
                clearInterval(this._groupPollTimer);
                this._groupPollTimer = null;
            }
        },

        startHeartbeat(sessionId) {
            this.stopHeartbeat();
            if (!sessionId) return;
            this._groupHeartbeatTimer = setInterval(async () => {
                if (!this.token) return;
                try {
                    await this.apiFetch('/api/live-sessions/' + encodeURIComponent(sessionId) + '/heartbeat', {
                        method: 'POST'
                    });
                } catch (_) {}
            }, 40000);
        },

        stopHeartbeat() {
            if (this._groupHeartbeatTimer) {
                clearInterval(this._groupHeartbeatTimer);
                this._groupHeartbeatTimer = null;
            }
        },

        handleGroupsHash(parts) {
            if (Array.isArray(parts) && parts[0] === 'groups' && parts[1]) {
                return this.openGroup(parts[1]);
            }
            if (!this.closeGroup()) {
                return false;
            }
            return this.loadGroups();
        },

        cleanupGroups() {
            this.leaveGroupCall();
            this.stopGroupPolling();
            this.stopHeartbeat();
        }
    };
};
