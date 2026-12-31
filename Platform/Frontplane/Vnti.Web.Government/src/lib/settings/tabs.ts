/** ADR-093 decision on Country settings: six tabs over one form. A refusal of the service names its field in words; this finds the tab. */
export const settingsTabs = ['apply', 'cases', 'checks', 'countries', 'look', 'general'] as const;
export type SettingsTab = (typeof settingsTabs)[number];

const words: [SettingsTab, RegExp][] = [
	['general', /time ?zone/i],
	['countries', /withheld|legal bas|requests? .*days|risk level.*countr/i],
	['checks', /workflow|fines|connection|risk|criteri|face|likelihood|severity/i],
	['cases', /reason|claim|due|after an approval|information request|respond/i],
	['look', /colou?r|logo|title|slogan|backdrop|brand/i],
	['apply', /age|passport|clearance|reapply|refusal/i]
];

export const tabOfProblem = (text: string): SettingsTab | null => words.find(([, w]) => w.test(text))?.[0] ?? null;
