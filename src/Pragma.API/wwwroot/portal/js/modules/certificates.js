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

        getEligibilityExplanation(eligibilityCode, t, lang = 'az') {
            const l = (lang || (typeof localStorage !== 'undefined' && localStorage.getItem('pragma-lang')) || 'az').toLowerCase();
            switch (eligibilityCode) {
                case 1:
                    return {
                        title: t('cert_status_diploma') || (l === 'ru' ? 'Диплом (с отличием)' : (l === 'en' ? 'Diploma (Honors)' : 'Diplom (Müvəffəqiyyətlə bitirmə)')),
                        desc: l === 'ru'
                            ? 'Официальный итоговый балл студента составляет 70.0 или выше, и лимит пропусков не превышен.'
                            : (l === 'en'
                                ? 'The student achieved an official final score of 70.0 or higher without exceeding the absence limit.'
                                : 'Tələbənin rəsmi yekun balı 70.0 və ya daha yüksəkdir və qayıb limiti aşılmayıb.'),
                        badgeClass: 'bg-emerald-100 text-emerald-800 dark:bg-emerald-950 dark:text-emerald-300'
                    };
                case 2:
                    return {
                        title: t('cert_status_attendance') || (l === 'ru' ? 'Сертификат участия' : (l === 'en' ? 'Certificate of Attendance' : 'Dərsdə İştirak Sertifikatı')),
                        desc: l === 'ru'
                            ? 'Студент посещал занятия, но официальный итоговый балл ниже 70.0 (лимит пропусков не превышен).'
                            : (l === 'en'
                                ? 'The student attended classes, but the official final score is below 70.0 (absence limit not exceeded).'
                                : 'Tələbə dərslərdə iştirak edib, lakin rəsmi yekun balı 70.0-dən aşağıdır (qayıb limiti aşılmayıb).'),
                        badgeClass: 'bg-blue-100 text-blue-800 dark:bg-blue-950 dark:text-blue-300'
                    };
                case 3:
                    return {
                        title: t('cert_status_not_eligible') || (l === 'ru' ? 'Сертификат не выдаётся' : (l === 'en' ? 'Not Eligible' : 'Sertifikat verilmir')),
                        desc: l === 'ru'
                            ? 'Студент превысил лимит пропусков или был отчислен из группы.'
                            : (l === 'en'
                                ? 'The student exceeded the absence limit or was dropped from the cohort.'
                                : 'Tələbə qayıb limitini aşıb və ya kursdan xaric edilib.'),
                        badgeClass: 'bg-red-100 text-red-800 dark:bg-red-950 dark:text-red-300'
                    };
                default:
                    return {
                        title: t('cert_status_pending') || (l === 'ru' ? 'Ожидает решения' : (l === 'en' ? 'Pending Decision' : 'Qərar Gözlənilir')),
                        desc: l === 'ru'
                            ? 'Когорта ещё не завершена или итоговое оценивание не окончено.'
                            : (l === 'en'
                                ? 'The cohort has not finished yet or final grading is still in progress.'
                                : 'Kohort hələ bitməyib və ya yekun qiymətləndirmə tamamlanmayıb.'),
                        badgeClass: 'bg-neutral-100 text-neutral-700 dark:bg-neutral-800 dark:text-neutral-300'
                    };
            }
        }
    };
})(typeof self !== 'undefined' ? self : this);
