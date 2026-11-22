/**
 * Pragma LMS - Certificates Module (certificates.js)
 * Manages certificate eligibility rules explanation, token-based PDF blob download,
 * and public QR verification link helpers.
 */
(function (root) {
    'use strict';
    root.PragmaModules = root.PragmaModules || {};

    root.PragmaModules.certificates = {
        async downloadSelfPacedCertificatePdf(courseId) {
            return await window.PragmaApi.downloadBlob(
                `courses/${courseId}/certificate/download`,
                `Pragma_Certificate_${courseId.substring(0, 8)}.pdf`
            );
        },

        async downloadCohortCertificatePdf(certificateId) {
            return await window.PragmaApi.downloadBlob(
                `certificates/${certificateId}/download`,
                `Pragma_Certificate_${certificateId.substring(0, 8)}.pdf`
            );
        },

        async verifyCertificate(code) {
            return await window.PragmaApi.get(`certificates/verify/${encodeURIComponent(code)}`);
        },

        getEligibilityExplanation(eligibilityCode, t) {
            switch (eligibilityCode) {
                case 1:
                    return {
                        title: t('cert_status_diploma') || 'Diplom (Müvəffəqiyyətlə bitirmə)',
                        desc: 'Tələbənin rəsmi yekun balı 70.0 və ya daha yüksəkdir və qayıb limiti aşılmayıb.',
                        badgeClass: 'bg-emerald-100 text-emerald-800 dark:bg-emerald-950 dark:text-emerald-300'
                    };
                case 2:
                    return {
                        title: t('cert_status_attendance') || 'Dərsdə İştirak Sertifikatı',
                        desc: 'Tələbə dərslərdə iştirak edib, lakin rəsmi yekun balı 70.0-dən aşağıdır (qayıb limiti aşılmayıb).',
                        badgeClass: 'bg-blue-100 text-blue-800 dark:bg-blue-950 dark:text-blue-300'
                    };
                case 3:
                    return {
                        title: t('cert_status_not_eligible') || 'Sertifikat verilmir',
                        desc: 'Tələbə qayıb limitini aşıb və ya kursdan xaric edilib.',
                        badgeClass: 'bg-red-100 text-red-800 dark:bg-red-950 dark:text-red-300'
                    };
                default:
                    return {
                        title: t('cert_status_pending') || 'Qərar Gözlənilir',
                        desc: 'Kohort hələ bitməyib və ya yekun qiymətləndirmə tamamlanmayıb.',
                        badgeClass: 'bg-neutral-100 text-neutral-700 dark:bg-neutral-800 dark:text-neutral-300'
                    };
            }
        }
    };
})(typeof self !== 'undefined' ? self : this);
