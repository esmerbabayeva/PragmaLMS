/**
 * Pragma LMS - i18n Translation Engine (i18n.js)
 * Manages multilingual dictionaries (AZ / EN / RU), fallback logic, and badge localization.
 */
(function (root, factory) {
    if (typeof define === 'function' && define.amd) {
        define([], factory);
    } else if (typeof module === 'object' && module.exports) {
        module.exports = factory();
    } else {
        root.PragmaTranslation = factory();
    }
}(typeof self !== 'undefined' ? self : this, function () {
    'use strict';

    const missingKeyWarnings = new Set();

    function getTranslations() {
        return window.PragmaI18n || { az: {}, en: {}, ru: {} };
    }

    function getBadgeTranslations() {
        return window.PragmaBadgeI18n || { az: {}, en: {}, ru: {} };
    }

    function t(key, currentLang = 'az', fallbackText = '') {
        if (!key) return '';
        const trans = getTranslations();
        const lang = currentLang || 'az';
        const langObj = trans[lang] || trans['az'];

        let val = langObj ? (langObj[key] !== undefined ? langObj[key] : langObj[key.toLowerCase()]) : undefined;
        if (val !== undefined) return val;

        const azDict = trans['az'];
        if (azDict) {
            val = azDict[key] !== undefined ? azDict[key] : azDict[key.toLowerCase()];
            if (val !== undefined) return val;
        }

        const warnKey = `${lang}:${key}`;
        if (!missingKeyWarnings.has(warnKey)) {
            missingKeyWarnings.add(warnKey);
            if (typeof console !== 'undefined' && console.warn) {
                console.warn(`[i18n] Missing translation key '${key}' for lang '${lang}'`);
            }
        }
        return fallbackText || '';
    }

    function getBadgeName(badge, currentLang = 'az') {
        if (!badge) return '';
        const badgeTrans = getBadgeTranslations();
        const lang = currentLang || 'az';
        const dict = badgeTrans[lang] || badgeTrans['az'] || {};
        const code = (badge.badgeCode || badge.code || '').toUpperCase();
        if (code && dict[code]) return dict[code].name;

        const name = (badge.badgeName || '').toLowerCase();
        if (name.includes('məzun') || name.includes('graduate') || name.includes('выпускник')) return dict['GRADUATE'] ? dict['GRADUATE'].name : badge.badgeName;
        if (name.includes('quiz') || name.includes('test') || name.includes('квиз')) return dict['QUIZ_MASTER'] ? dict['QUIZ_MASTER'].name : badge.badgeName;
        if (name.includes('ilk') || name.includes('first') || name.includes('перв')) return dict['FIRST_LESSON'] ? dict['FIRST_LESSON'].name : badge.badgeName;
        if (name.includes('7')) return dict['STREAK_7'] ? dict['STREAK_7'].name : badge.badgeName;
        if (name.includes('3')) return dict['STREAK_3'] ? dict['STREAK_3'].name : badge.badgeName;

        return badge.badgeName || badge.name || '';
    }

    function getBadgeDesc(badge, currentLang = 'az') {
        if (!badge) return '';
        const badgeTrans = getBadgeTranslations();
        const lang = currentLang || 'az';
        const dict = badgeTrans[lang] || badgeTrans['az'] || {};
        const code = (badge.badgeCode || badge.code || '').toUpperCase();
        if (code && dict[code]) return dict[code].desc;

        const name = (badge.badgeName || '').toLowerCase();
        if (name.includes('məzun') || name.includes('graduate') || name.includes('выпускник')) return dict['GRADUATE'] ? dict['GRADUATE'].desc : badge.description;
        if (name.includes('quiz') || name.includes('test') || name.includes('квиз')) return dict['QUIZ_MASTER'] ? dict['QUIZ_MASTER'].desc : badge.description;
        if (name.includes('ilk') || name.includes('first') || name.includes('перв')) return dict['FIRST_LESSON'] ? dict['FIRST_LESSON'].desc : badge.description;
        if (name.includes('7')) return dict['STREAK_7'] ? dict['STREAK_7'].desc : badge.description;
        if (name.includes('3')) return dict['STREAK_3'] ? dict['STREAK_3'].desc : badge.description;

        return badge.description || '';
    }

    return {
        t,
        getBadgeName,
        getBadgeDesc,
        getTranslations,
        getBadgeTranslations
    };
}));
