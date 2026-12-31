import { fail, type Cookies } from '@sveltejs/kit';
import { parsePhoneNumberFromString } from 'libphonenumber-js/min';
import { ApiError, message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import { beforeIdentityCheck, differing, identityReady, MAX_PAGE_BYTES, underReview } from '#lib/profile/documents.js';
import { isOccupationGroup } from '#lib/profile/occupations.js';
import { isEmploymentStatus, namesCompany, needsRole } from '#lib/profile/employment.js';
import type { Locale } from '@vnti/ui/i18n';
import type { Employer, NameView, ProfileView } from '#lib/types.js';

/**
 * The profile's form handlers, shared by the profile page and the guided application (ADR-063, walkthrough items 15
 * and 18). Each returns `{ section, saved }` or a `fail(400, { section, error })`.
 */
type Event = { request: Request; cookies: Cookies; locals: { locale: Locale } };

const text = (form: FormData, name: string) => String(form.get(name) ?? '').trim();

function personalFrom(form: FormData) {
	const resident = form.get('resident') === 'on';
	return {
		// ADR-083: one field; the home service splits it, by the chip when that was read.
		fullName: text(form, 'fullName'),
		dateOfBirth: text(form, 'dateOfBirth'),
		nationality: text(form, 'nationality').toUpperCase(),
		// ADR-063: no visit question. A citizen of a country that is not a member either lives in this country with a
		// residence permit (ADR-061) or is partially verified until a border confirms them in person; the server decides.
		residencePermitNumber: resident ? text(form, 'residencePermitNumber').toUpperCase() || null : null
	};
}

const documentFrom = (form: FormData) => ({
	documentType: String(form.get('documentType') ?? 'P'),
	// ADR-083: not asked for a passport; the home service takes the chip's, or the traveller's own country.
	issuingCountry: text(form, 'issuingCountry').toUpperCase() || null,
	// As the home service keeps it: a space or hyphen typed in the number is not part of it.
	number: text(form, 'number').toUpperCase().replace(/[^\p{L}\p{N}]/gu, ''),
	expiresOn: text(form, 'expiresOn'),
	// ADR-079: a passport without a chip is accepted by an officer who sees a picture of its page.
	withoutChip: text(form, 'chip') === 'no'
});

/**
 * Saves the personal details. Once identity is verified the home service refuses them, so they are sent only when the
 * traveller changed one; the rest of the page can then still be saved.
 */
async function putPersonal(cookies: Cookies, form: FormData) {
	const details = personalFrom(form);
	const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile');
	const now = profile.personal;
	const same = (a: string, b = '') => a.trim().replace(/\s+/g, ' ').toUpperCase() === b.trim().replace(/\s+/g, ' ').toUpperCase();
	const unchanged =
		!!now && !details.residencePermitNumber && same(details.fullName, now.fullName) && details.dateOfBirth === now.dateOfBirth && same(details.nationality, now.nationality);
	if (unchanged && !beforeIdentityCheck(profile)) return;
	await api.call(cookies, '/api/traveller/profile/personal', { method: 'PUT', body: JSON.stringify(details) });
}

/**
 * Saves the passport fields that stand in one form with the rest. They show the passport in use, so they are sent only
 * when one was changed; empty fields keep what is there.
 */
async function putDocument(cookies: Cookies, form: FormData, locale: Locale) {
	const typed = documentFrom(form);
	if (typed.number) await putTyped(cookies, form, typed, locale);
	await putPassportPage(cookies, form, locale);
}

async function putTyped(cookies: Cookies, form: FormData, typed: ReturnType<typeof documentFrom>, locale: Locale) {
	if (typed.documentType === 'P' && !text(form, 'chip')) throw new Error(i18n(locale).t('profile.passport.chipRequired'));
	const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile');
	const now = profile.documents.find((d) => d.status === 'Active' && d.documentType === typed.documentType);
	if (now && now.number === typed.number && (!typed.issuingCountry || now.issuingCountry === typed.issuingCountry) && now.expiresOn === typed.expiresOn && !!now.withoutChip === typed.withoutChip) return;
	// ADR-083: that the phone could not read the chip was found out in the app, and stays with a corrected number.
	const chipUnreadable = typed.withoutChip && !!now?.chipUnreadable;
	await api.call(cookies, '/api/traveller/profile/documents', { method: 'POST', body: JSON.stringify({ ...typed, chipUnreadable }) });
}

/** ADR-079: sends the picture of the passport page when one was chosen; a passport without a chip needs it. */
async function putPassportPage(cookies: Cookies, form: FormData, locale: Locale) {
	const { t } = i18n(locale);
	const file = form.get('passportPage');
	const chosen = file instanceof File && file.size > 0 ? file : null;
	if (!chosen && text(form, 'chip') !== 'no') return;
	const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile');
	const passport = profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P');
	if (!passport?.withoutChip) return;
	if (!chosen) {
		if (passport.hasPagePicture) return;
		throw new Error(t('profile.passport.pageRequired'));
	}
	if (!['image/jpeg', 'image/png'].includes(chosen.type)) throw new Error(t('profile.passport.pageType'));
	if (chosen.size > MAX_PAGE_BYTES) throw new Error(t('profile.passport.pageSize'));
	const contentBase64 = Buffer.from(await chosen.arrayBuffer()).toString('base64');
	try {
		await api.call(cookies, `/api/traveller/profile/documents/${passport.id}/page`, { method: 'POST', body: JSON.stringify({ mediaType: chosen.type, contentBase64 }) });
	} catch (error) {
		throw error instanceof ApiError && error.code === 'no-face' ? new Error(t('profile.passport.noFace')) : error;
	}
}

export async function savePersonal({ request, cookies }: Event) {
	const form = await request.formData();
	try {
		await putPersonal(cookies, form);
		return { section: 'personal', saved: true };
	} catch (error) {
		return fail(400, { section: 'personal', error: message(error) });
	}
}

export async function saveDocument({ request, cookies }: Event) {
	const form = await request.formData();
	try {
		await api.call(cookies, '/api/traveller/profile/documents', { method: 'POST', body: JSON.stringify(documentFrom(form)) });
		return { section: 'document', saved: true };
	} catch (error) {
		return fail(400, { section: 'document', error: message(error) });
	}
}

/** ADR-077: takes a document off the profile; the home service refuses once the identity check passed or an application carries it. */
export async function removeDocument({ request, cookies }: Event) {
	const form = await request.formData();
	try {
		await api.call(cookies, `/api/traveller/profile/documents/${encodeURIComponent(text(form, 'id'))}`, { method: 'DELETE' });
		return { section: 'documents', saved: true, removed: text(form, 'documentType') };
	} catch (error) {
		return fail(400, { section: 'documents', error: message(error) });
	}
}

/**
 * ADR-063: the role is an ISCO-08 major group and the country one of the world list; no registration number.
 * Ahmad 22 December 2026: the employment status decides what is asked (EmployerFields). No status: nothing is kept.
 * Returns undefined when there is nothing to change, null to remove, or the employer to save.
 */
function employerFrom(form: FormData, locale: Locale): { employer: Employer | null | undefined } | { error: string } {
	const { t } = i18n(locale);
	const status = text(form, 'employmentStatus');
	if (!status) return { employer: form.get('employerHad') === '1' ? null : undefined };
	if (!isEmploymentStatus(status)) return { error: t('profile.employer.statusPlaceholder') };
	if (!namesCompany(status)) return { employer: { organisation: '', role: '', country: '', registrationNumber: null, status } };
	const role = text(form, 'role');
	if (role && !isOccupationGroup(role)) return { error: t('profile.employer.roleRequired') };
	if (needsRole(status) && !role) return { error: t('profile.employer.roleRequired') };
	return { employer: { organisation: text(form, 'organisation'), role, country: text(form, 'employerCountry').toUpperCase(), registrationNumber: null, status } };
}

async function putEmployer(cookies: Cookies, employer: Employer | null) {
	const result = await api.call<{ informed: string[] }>(cookies, '/api/traveller/profile/employer', { method: 'PUT', body: JSON.stringify({ employer }) });
	return result.informed;
}

/** The employer fields as typed, complete or not, to show them again later in the guided application. */
export const employerDraft = (form: FormData): Employer => ({ organisation: text(form, 'organisation'), role: text(form, 'role'), country: text(form, 'employerCountry').toUpperCase(), registrationNumber: null, status: text(form, 'employmentStatus') });

/** The employer fields inside another form (the guided application's requirements step): an error message, or null. */
export async function saveEmployerFields(cookies: Cookies, form: FormData, locale: Locale): Promise<string | null> {
	if (!form.has('employmentStatus')) return null;
	const parsed = employerFrom(form, locale);
	if ('error' in parsed) return parsed.error;
	if (parsed.employer === undefined) return null;
	try {
		await putEmployer(cookies, parsed.employer);
		return null;
	} catch (error) {
		return message(error);
	}
}

export async function saveEmployer({ request, cookies, locals }: Event) {
	const form = await request.formData();
	const parsed = employerFrom(form, locals.locale);
	if ('error' in parsed) return fail(400, { section: 'employer', error: parsed.error });
	if (parsed.employer === undefined) return { section: 'employer', saved: true, informed: [] as string[] };
	try {
		return { section: 'employer', saved: true, informed: await putEmployer(cookies, parsed.employer) };
	} catch (error) {
		return fail(400, { section: 'employer', error: message(error) });
	}
}

const contactNames = ['addressLine1', 'addressLine2', 'city', 'region', 'postalCode', 'country', 'phone'];

/**
 * ADR-051 decision 6, ADR-063: address and phone; the phone must be valid for the country code chosen. With one Save
 * for the profile (Ahmad 22 December 2026), empty contact fields keep nothing (and remove what was kept).
 */
export function contactFrom(form: FormData, locale: Locale): { contact: ContactInput | null | undefined } | { error: string } {
	const value = (name: string) => text(form, name) || null;
	if (form.get('remove') === '1' || contactNames.every((name) => !value(name))) return { contact: form.get('contactHad') === '1' || form.get('remove') === '1' ? null : undefined };
	const phone = value('phone');
	if (phone && !parsePhoneNumberFromString(phone)?.isValid()) return { error: i18n(locale).t('phone.invalidAny') };
	return { contact: { addressLine1: value('addressLine1'), addressLine2: value('addressLine2'), city: value('city'), region: value('region'), postalCode: value('postalCode'), country: (value('country') ?? '').toUpperCase(), phone, ...cityOf(form) } };
}

type ContactInput = { addressLine1: string | null; addressLine2: string | null; city: string | null; region: string | null; postalCode: string | null; country: string; phone: string | null; cityCode: string | null; cityNotListed: boolean };

/** ADR-098: a city of the country's list, or one the traveller says is not in it. */
const cityOf = (form: FormData) => ({ cityCode: form.get('cityNotListed') === '1' ? null : text(form, 'cityCode') || null, cityNotListed: form.get('cityNotListed') === '1' });

/** The address and phone as typed, complete or not, to show them again later in the guided application. */
export const contactDraft = (form: FormData) => ({ ...Object.fromEntries(contactNames.map((name) => [name, text(form, name)])), ...cityOf(form) });

/** The address and phone inside another form (the guided application's requirements step): an error message, or null. */
export async function saveContactFields(cookies: Cookies, form: FormData, locale: Locale): Promise<string | null> {
	if (!form.has('addressLine1')) return null;
	const parsed = contactFrom(form, locale);
	if ('error' in parsed) return parsed.error;
	if (parsed.contact === undefined) return null;
	try {
		await api.call(cookies, '/api/traveller/profile/contact', { method: 'PUT', body: JSON.stringify({ contact: parsed.contact }) });
		return null;
	} catch (error) {
		return message(error);
	}
}

export async function saveContact({ request, cookies, locals }: Event) {
	const parsed = contactFrom(await request.formData(), locals.locale);
	if ('error' in parsed) return fail(400, { section: 'contact', error: parsed.error });
	if (parsed.contact === undefined) return { section: 'contact', saved: true };
	try {
		await api.call(cookies, '/api/traveller/profile/contact', { method: 'PUT', body: JSON.stringify({ contact: parsed.contact }) });
		return { section: 'contact', saved: true };
	} catch (error) {
		return fail(400, { section: 'contact', error: message(error) });
	}
}

/**
 * Ahmad 22 December 2026: one Save for the profile. Personal details, the passport (only when changed), contact and employer are saved in that order; the first failure stops and names its section.
 */
export async function saveProfile({ request, cookies, locals }: Event) {
	const form = await request.formData();
	const contact = contactFrom(form, locals.locale);
	if ('error' in contact) return fail(400, { section: 'contact', error: contact.error });
	const employer = employerFrom(form, locals.locale);
	if ('error' in employer) return fail(400, { section: 'employer', error: employer.error });
	const step = async (section: string, run: () => Promise<unknown>) => {
		try {
			await run();
			return null;
		} catch (error) {
			return fail(400, { section, error: message(error) });
		}
	};
	const failed =
		(await step('personal', () => putPersonal(cookies, form))) ??
		(await step('document', () => putDocument(cookies, form, locals.locale))) ??
		(contact.contact !== undefined ? await step('contact', () => api.call(cookies, '/api/traveller/profile/contact', { method: 'PUT', body: JSON.stringify({ contact: contact.contact }) })) : null);
	if (failed) return failed;
	// Ahmad 22 December 2026: names and financial files are saved with the rest of the profile.
	const namesFailed = await saveNamesFrom(form, cookies);
	if (namesFailed) return namesFailed;
	const financialFailed = await saveFinancialFrom(form, cookies, locals.locale);
	if (financialFailed) return financialFailed;
	let informed: string[] = [];
	if (employer.employer !== undefined) {
		try {
			informed = await putEmployer(cookies, employer.employer);
		} catch (error) {
			return fail(400, { section: 'employer', error: message(error) });
		}
	}
	return { section: 'profile', saved: true, informed };
}

async function saveNamesFrom(form: FormData, cookies: Cookies) {
	const raw = form.get('names');
	if (typeof raw !== 'string') return null;
	let rows: Pick<NameView, 'script' | 'purpose' | 'givenNames' | 'surname'>[];
	try {
		rows = JSON.parse(raw);
	} catch {
		return fail(400, { section: 'names', error: 'The names could not be read.' });
	}
	const names = (Array.isArray(rows) ? rows : []).map((n) => ({
		script: String(n.script ?? ''),
		purpose: String(n.purpose ?? 'native'),
		givenNames: String(n.givenNames ?? '').trim(),
		surname: String(n.surname ?? '').trim(),
		transliterationScheme: null
	}));
	try {
		await api.call(cookies, '/api/traveller/profile/names', { method: 'PUT', body: JSON.stringify(names) });
		return null;
	} catch (error) {
		return fail(400, { section: 'names', error: message(error) });
	}
}

async function saveFinancialFrom(form: FormData, cookies: Cookies, locale: Locale) {
	const { t } = i18n(locale);
	try {
		for (const id of form.getAll('financialRemove').map(String).filter(Boolean)) {
			await api.call(cookies, `/api/traveller/financial/${encodeURIComponent(id)}`, { method: 'DELETE' });
		}
		const file = form.get('financialFile');
		if (file instanceof File && file.size > 0) {
			if (file.size > 5 * 1024 * 1024) return fail(400, { section: 'financial', error: t('profile.financial.fileSize') });
			const contentBase64 = Buffer.from(await file.arrayBuffer()).toString('base64');
			await api.call(cookies, '/api/traveller/financial/documents', { method: 'POST', body: JSON.stringify({ fileName: file.name, mediaType: file.type, contentBase64 }) });
		}
		return null;
	} catch (error) {
		return fail(400, { section: 'financial', error: message(error) });
	}
}

/** The guided application's first step (ADR-063 item 18): personal details and passport, saved together. */
export async function saveDetails({ request, cookies, locals }: Event) {
	const form = await request.formData();
	try {
		await putPersonal(cookies, form);
	} catch (error) {
		return fail(400, { section: 'personal', error: message(error) });
	}
	try {
		await putDocument(cookies, form, locals.locale);
	} catch (error) {
		return fail(400, { section: 'document', error: message(error) });
	}
	return { section: 'details', saved: true };
}

/** ADR-063: a bank statement, payslip or salary certificate, uploaded only (no bank connection). */
export async function uploadFinancial({ request, cookies, locals }: Event) {
	const form = await request.formData();
	const file = form.get('file');
	const { t } = i18n(locals.locale);
	if (!(file instanceof File) || file.size === 0) return fail(400, { section: 'financial', error: t('profile.financial.fileType') });
	if (file.size > 5 * 1024 * 1024) return fail(400, { section: 'financial', error: t('profile.financial.fileSize') });
	const contentBase64 = Buffer.from(await file.arrayBuffer()).toString('base64');
	try {
		await api.call(cookies, '/api/traveller/financial/documents', { method: 'POST', body: JSON.stringify({ fileName: file.name, mediaType: file.type, contentBase64 }) });
		return { section: 'financial', saved: true };
	} catch (error) {
		return fail(400, { section: 'financial', error: message(error) });
	}
}

export async function deleteFinancial({ request, cookies }: Event) {
	const form = await request.formData();
	try {
		await api.call(cookies, `/api/traveller/financial/${encodeURIComponent(text(form, 'id'))}`, { method: 'DELETE' });
		return { section: 'financial', saved: true };
	} catch (error) {
		return fail(400, { section: 'financial', error: message(error) });
	}
}

export async function deleteFile({ request, cookies }: Event) {
	const id = text(await request.formData(), 'id');
	try {
		await api.call(cookies, `/api/traveller/attachments/${encodeURIComponent(id)}`, { method: 'DELETE' });
		return { section: 'files', saved: true };
	} catch (error) {
		return fail(400, { section: 'files', error: message(error) });
	}
}

/**
 * Ahmad 22 December 2026: a verification that did not pass must say so. The profile stays inactive, so the traveller is
 * told which checks of the latest attempt failed instead of seeing nothing happen. ADR-077: and why, for each check.
 */
export async function verifyIdentity({ request, cookies, locals }: Event) {
	const form = await request.formData();
	const error = await checkIdentity(cookies, locals.locale, text(form, 'faceToken'));
	return error ? fail(400, { section: 'identity', error }) : { section: 'identity', saved: true };
}

/**
 * Asks the home service to verify the passport holder with a capture reference (typed, or brought back by the
 * provider's hosted capture page). Returns null when the profile is active or under review, else what failed.
 */
export async function checkIdentity(cookies: Cookies, locale: Locale, faceToken: string): Promise<string | null> {
	let profile: ProfileView;
	try {
		profile = await api.call<ProfileView>(cookies, '/api/traveller/profile/verify-identity', { method: 'POST', body: JSON.stringify({ faceToken }) });
	} catch (error) {
		return message(error);
	}
	// ADR-086: a verified profile stays so when a repeated check does not pass; the answer says which it was.
	if ((profile.status === 'Active' && profile.checkPassed !== false) || underReview(profile)) return null;
	const { t, status } = i18n(locale);
	const latest = new Map<string, ProfileView['evidence'][number]>();
	for (const e of profile.evidence) {
		const seen = latest.get(e.kind);
		if (!seen || e.observedAt > seen.observedAt) latest.set(e.kind, e);
	}
	const all = [...latest.values()].filter((e) => e.outcome !== 'Passed' && e.outcome !== 'NotChecked' && !e.informative);
	// The home service's own verdict on the document repeats the chip's: one problem, one line, and not about the country.
	const failed = all.filter((e) => !(e.kind === 'DocumentAuthenticity' && e.provider === 'vnti-home' && all.some((o) => o.kind === 'ChipPassiveAuthentication' || o.kind === 'ChipAuthenticity')));
	if (failed.length === 0) return t('profile.identity.failed');
	const why = (e: (typeof failed)[number]) => {
		const keys = [e.reasonCode && `profile.identity.why.${e.kind}.${e.reasonCode}`, `profile.identity.why.${e.kind}`, 'profile.identity.why.other'];
		const key = keys.find((k) => k && t(k) !== k);
		return t(key || 'profile.identity.why.other');
	};
	const differs = (e: (typeof failed)[number]) => t('profile.identity.mismatch', { fields: differing(e.mismatches ?? []).map((m) => t(`profile.identity.field.${m}`)).join(locale === 'ar' ? '، ' : ', ') });
	// One line per check, so the traveller sees which one failed and what to do about it.
	return [t('profile.identity.failed'), ...failed.map((e) => (e.kind === 'DocumentDataMatch' && e.mismatches?.length ? differs(e) : `${status(e.kind)}: ${why(e)}`)), ...(identityReady(profile) ? [t('profile.identity.earlierStands')] : [])].join('\n');
}

type NameInput = Pick<NameView, 'script' | 'purpose' | 'givenNames' | 'surname'> & { id?: string };

/** ADR-063: names in other scripts, aliases and previous names; no transliteration scheme is asked. */
export async function addName({ request, cookies }: Event) {
	const form = await request.formData();
	const added = { script: text(form, 'script'), purpose: text(form, 'purpose') || 'native', givenNames: text(form, 'givenNames'), surname: text(form, 'surname') };
	return saveNames(cookies, (names) => [...names, added]);
}

export async function removeName({ request, cookies }: Event) {
	const id = text(await request.formData(), 'id');
	return saveNames(cookies, (names) => names.filter((n) => n.id !== id));
}

async function saveNames(cookies: Cookies, change: (names: NameInput[]) => NameInput[]) {
	try {
		const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile');
		const names = change(profile.names).map(({ script, purpose, givenNames, surname }) => ({ script, purpose, givenNames, surname, transliterationScheme: null }));
		await api.call(cookies, '/api/traveller/profile/names', { method: 'PUT', body: JSON.stringify(names) });
		return { section: 'names', saved: true };
	} catch (error) {
		return fail(400, { section: 'names', error: message(error) });
	}
}
