/**
 * Pragma LMS - Real-time notifications via SignalR (/hubs/notifications) with graceful fallback.
 */
(function (root) {
    'use strict';

    const hubState = {
        connection: null,
        activeToken: '',
        failedToken: '',
        intentionallyStopped: false,
        fallbackWarned: false,
        opChain: Promise.resolve()
    };

    function warnOnce(message) {
        if (hubState.fallbackWarned) return;
        hubState.fallbackWarned = true;
        if (typeof console !== 'undefined' && console.warn) {
            console.warn(message);
        }
    }

    function enqueue(task) {
        hubState.opChain = hubState.opChain.then(task, task);
        return hubState.opChain;
    }

    async function stopInternal(self, resetFailure = false) {
        hubState.intentionallyStopped = true;
        hubState.activeToken = '';
        if (resetFailure) {
            hubState.failedToken = '';
            hubState.fallbackWarned = false;
        }
        if (self) self.signalRConnected = false;
        const prev = hubState.connection;
        hubState.connection = null;
        if (prev) {
            await prev.stop().catch(() => {});
        }
    }

    root.PragmaRealtimeNotifications = function () {
        return {
            signalRConnected: false,

            startNotificationHub() {
                const self = this;
                return enqueue(async () => {
                    const token = self.token || '';
                    if (!token) {
                        await stopInternal(self, true);
                        return;
                    }

                    if (!root.signalR || typeof root.signalR.HubConnectionBuilder !== 'function') {
                        warnOnce('[SignalR] Client library unavailable; using polling fallback.');
                        self.signalRConnected = false;
                        return;
                    }

                    const HubConnectionState = root.signalR.HubConnectionState || {};
                    if (
                        (hubState.connection &&
                            hubState.activeToken === token &&
                            hubState.connection.state !== HubConnectionState.Disconnected) ||
                        hubState.failedToken === token
                    ) {
                        return;
                    }

                    await stopInternal(self, false);
                    hubState.intentionallyStopped = false;
                    hubState.activeToken = token;
                    hubState.failedToken = '';

                    const silentLogger = {
                        log(logLevel) {
                            const errorLevel = root.signalR?.LogLevel?.Error ?? 4;
                            if (logLevel >= errorLevel) {
                                warnOnce('[SignalR] Real-time hub unavailable; using polling fallback.');
                            }
                        }
                    };

                    const conn = new root.signalR.HubConnectionBuilder()
                        .withUrl('/hubs/notifications', {
                            accessTokenFactory: () => self.token || localStorage.getItem('pragma-token') || ''
                        })
                        .withAutomaticReconnect([0, 2000, 10000, 30000])
                        .configureLogging(silentLogger)
                        .build();

                    conn.on('notificationReceived', (payload) => {
                        if (!hubState.intentionallyStopped) {
                            self.handleRealtimeNotification(payload);
                        }
                    });

                    conn.onreconnecting(() => {
                        self.signalRConnected = false;
                    });

                    conn.onreconnected(() => {
                        if (hubState.connection === conn && !hubState.intentionallyStopped) {
                            hubState.fallbackWarned = false;
                            self.signalRConnected = true;
                            self.refreshUnreadNotificationCount();
                        }
                    });

                    conn.onclose(() => {
                        if (hubState.connection === conn) {
                            hubState.connection = null;
                            hubState.activeToken = '';
                            self.signalRConnected = false;
                            if (!hubState.intentionallyStopped) {
                                warnOnce('[SignalR] Connection closed; using polling fallback.');
                            }
                        }
                    });

                    hubState.connection = conn;

                    try {
                        await conn.start();
                        if (!self.token || hubState.intentionallyStopped || hubState.connection !== conn) {
                            await conn.stop().catch(() => {});
                            return;
                        }
                        hubState.fallbackWarned = false;
                        hubState.failedToken = '';
                        self.signalRConnected = true;
                    } catch (_) {
                        if (hubState.connection === conn) {
                            hubState.connection = null;
                            hubState.activeToken = '';
                        }
                        hubState.failedToken = token;
                        self.signalRConnected = false;
                        await conn.stop().catch(() => {});
                        warnOnce('[SignalR] Real-time connection failed; using polling fallback.');
                    }
                });
            },

            stopNotificationHub() {
                const self = this;
                return enqueue(() => stopInternal(self, true));
            },

            handleRealtimeNotification(payload) {
                if (!payload || typeof payload !== 'object' || !this.token) return;
                const targetUrl = payload.targetUrl ?? payload.link ?? null;
                const item = {
                    id: payload.id || `rt-${Date.now()}`,
                    type: payload.type,
                    title: payload.title || '',
                    message: payload.message || '',
                    createdAtUtc: payload.createdAtUtc || new Date().toISOString(),
                    targetUrl,
                    isRead: false
                };

                const currentList = Array.isArray(this.notificationsList) ? this.notificationsList : [];
                const exists = item.id && currentList.some(n => String(n.id) === String(item.id));
                if (!exists) {
                    this.notificationsList = [item, ...currentList].slice(0, 50);
                    this.unreadNotificationCount = (Number(this.unreadNotificationCount) || 0) + 1;
                }

                const prefix = this.t('notif_realtime_toast_prefix');
                const backendText = [item.title, item.message].filter(Boolean).join(' — ');
                this.showToast(backendText ? `${prefix}: ${backendText}` : this.t('notif_realtime_new'), 'success');
            }
        };
    };
})(window);
