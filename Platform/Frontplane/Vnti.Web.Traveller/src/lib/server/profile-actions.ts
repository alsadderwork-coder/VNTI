import { fail, type Cookies } from '@sveltejs/kit';
import { parsePhoneNumberFromString } from 'libphonenumber-js/min';
import { message } from '@vnti/bff';
import { api } from '#lib/server/api.js';
import { i18n } from '#lib/i18n.js';
import { isOccupationGroup } from '#lib/profile/occupations.js';
import type { Locale } from '@vnti/ui/i18n';
import type { NameView, ProfileView } from '#lib/types.js';

/**
 * The profile's form handlers, shared by the profile page and the guided application (ADR-063, walkthrough items 15
 * and 18). Each returns `{ section, saved }` or a `fail(400, { section, error })`.
 */
type Event = { request: Request; cookies: Cookies; locals: { locale: Locale } };

const text = (form: FormData, name: string) => String(form.get(name) ?? '').trim();

export async function savePersonal({ request, cookies }: Event) {
	const form = await request.formData();
	const resident = form.get('resident') === 'on';
	const details = {
		givenNames: text(form, 'givenNames'),
		surname: text(form, 'surname'),
		dateOfBirth: text(form, 'dateOfBirth'),
		nationality: text(form, 'nationality').toUpperCase(),
		// ADR-063: no visit question. A citizen of a country that is not a member either lives in this country with a
		// residence permit (ADR-061) or is partially verified until a border confirms them in person; the server decides.
		residencePermitNumber: resident ? text(form, 'residencePermitNumber').toUpperCase() || null : null
	};
	try {
		await api.call(cookies, '/api/traveller/profile/personal', { method: 'PUT', body: JSON.stringify(details) });
		return { section: 'personal', saved: true };
	} catch (error) {
		return fail(400, { section: 'personal', error: message(error) });
	}
}

export async function saveDocument({ request, cookies }: Event) {
	const form = await request.formData();
	const input = {
		documentType: String(form.get('documentType') ?? 'P'),
		issuingCountry: text(form, 'issuingCountry').toUpperCase(),
		number: text(form, 'number').toUpperCase(),
		expiresOn: text(form, 'expiresOn')
	};
	try {
		await api.call(cookies, '/api/traveller/profile/documents', { method: 'POST', body: JSON.stringify(input) });
		return { section: 'document', saved: true };
	} catch (error) {
		return fail(400, { section: 'document', error: message(error) });
	}
}

/** ADR-063: the role is an ISCO-08 major group and the country one of the world list; no registration number. */
export async function saveEmployer({ request, cookies, locals }: Event) {
	const form = await request.formData();
	const remove = form.get('remove') === '1';
	const role = text(form, 'role');
	if (!remove && !isOccupationGroup(role)) {
		return fail(400, { section: 'employer', error: i18n(locals.locale).t('profile.employer.roleRequired') });
	}
	const employer = remove ? null : { organisation: text(form, 'organisation'), role, country: text(form, 'country').toUpperCase(), registrationNumber: null };
	try {
		const result = await api.call<{ informed: string[] }>(cookies, '/api/traveller/profile/employer', { method: 'PUT', body: JSON.stringify({ employer }) });
		return { section: 'employer', saved: true, informed: result.informed };
	} catch (error) {
		return fail(400, { section: 'employer', error: message(error) });
	}
}

/** ADR-051 decision 6, ADR-063: address and phone; the phone must be valid for the country code chosen. */
export async function saveContact({ request, cookies, locals }: Event) {
	const form = await request.formData();
	const value = (name: string) => text(form, name) || null;
	const remove = form.get('remove') === '1';
	const phone = value('phone');
	if (!remove && phone && !parsePhoneNumberFromString(phone)?.isValid()) {
		return fail(400, { section: 'contact', error: i18n(locals.locale).t('phone.invalidAny') });
	}
	const contact = remove
		? null
		: { addressLine1: value('addressLine1'), addressLine2: value('addressLine2'), city: value('city'), region: value('region'), postalCode: value('postalCode'), country: (value('country') ?? '').toUpperCase(), phone };
	try {
		await api.call(cookies, '/api/traveller/profile/contact', { method: 'PUT', body: JSON.stringify({ contact }) });
		return { section: 'contact', saved: true };
	} catch (error) {
		return fail(400, { section: 'contact', error: message(error) });
	}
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

export async function verifyIdentity({ request, cookies }: Event) {
	const form = await request.formData();
	try {
		await api.call(cookies, '/api/traveller/profile/verify-identity', { method: 'POST', body: JSON.stringify({ faceToken: text(form, 'faceToken') }) });
		return { section: 'identity', saved: true };
	} catch (error) {
		return fail(400, { section: 'identity', error: message(error) });
	}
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
