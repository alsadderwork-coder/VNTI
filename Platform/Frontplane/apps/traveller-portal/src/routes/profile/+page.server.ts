import { fail } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { DocumentTypeView, FinancialDocumentView, NameView, ProfileView } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireAccount(locals);
	const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd);
	const financial = await api.call<FinancialDocumentView[]>(cookies, '/api/traveller/financial').catch(() => []);
	const documentTypes = await api.call<DocumentTypeView[]>(cookies, '/api/traveller/document-types').catch(() => [{ code: 'P', label: 'Passport', travelDocument: true }]);
	return { profile, financial, documentTypes };
};

export const actions: Actions = {
	personal: async ({ request, cookies }) => {
		const form = await request.formData();
		const details = {
			givenNames: String(form.get('givenNames') ?? '').trim(),
			surname: String(form.get('surname') ?? '').trim(),
			dateOfBirth: String(form.get('dateOfBirth') ?? ''),
			nationality: String(form.get('nationality') ?? '').trim().toUpperCase()
		};
		try {
			await api.call(cookies, '/api/traveller/profile/personal', { method: 'PUT', body: JSON.stringify(details) });
			return { section: 'personal', saved: true };
		} catch (error) {
			return fail(400, { section: 'personal', error: message(error) });
		}
	},
	document: async ({ request, cookies }) => {
		const form = await request.formData();
		const input = {
			documentType: String(form.get('documentType') ?? 'P'),
			issuingCountry: String(form.get('issuingCountry') ?? '').trim().toUpperCase(),
			number: String(form.get('number') ?? '').trim().toUpperCase(),
			expiresOn: String(form.get('expiresOn') ?? '')
		};
		try {
			await api.call(cookies, '/api/traveller/profile/documents', { method: 'POST', body: JSON.stringify(input) });
			return { section: 'document', saved: true };
		} catch (error) {
			return fail(400, { section: 'document', error: message(error) });
		}
	},
	nameAdd: async ({ request, cookies }) => {
		const form = await request.formData();
		const added = {
			script: String(form.get('script') ?? ''),
			purpose: String(form.get('purpose') ?? 'native'),
			givenNames: String(form.get('givenNames') ?? '').trim(),
			surname: String(form.get('surname') ?? '').trim(),
			transliterationScheme: String(form.get('transliterationScheme') ?? '').trim() || null
		};
		return saveNames(cookies, (names) => [...names, added]);
	},
	nameRemove: async ({ request, cookies }) => {
		const id = String((await request.formData()).get('id'));
		return saveNames(cookies, (names) => names.filter((n) => n.id !== id));
	},
	financialUpload: async ({ request, cookies, locals }) => {
		const form = await request.formData();
		const file = form.get('file');
		if (!(file instanceof File) || file.size === 0) {
			return fail(400, { section: 'financial', error: i18n(locals.locale).t('profile.financial.fileType') });
		}
		if (file.size > 5 * 1024 * 1024) {
			return fail(400, { section: 'financial', error: i18n(locals.locale).t('profile.financial.fileSize') });
		}
		const contentBase64 = Buffer.from(await file.arrayBuffer()).toString('base64');
		try {
			await api.call(cookies, '/api/traveller/financial/documents', {
				method: 'POST',
				body: JSON.stringify({ fileName: file.name, mediaType: file.type, contentBase64 })
			});
			return { section: 'financial', saved: true };
		} catch (error) {
			return fail(400, { section: 'financial', error: message(error) });
		}
	},
	openBanking: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, '/api/traveller/financial/open-banking', {
				method: 'POST',
				body: JSON.stringify({ bankId: String(form.get('bankId') ?? '').trim() })
			});
			return { section: 'financial', saved: true };
		} catch (error) {
			return fail(400, { section: 'financial', error: message(error) });
		}
	},
	financialDelete: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, `/api/traveller/financial/${encodeURIComponent(String(form.get('id') ?? ''))}`, { method: 'DELETE' });
			return { section: 'financial', saved: true };
		} catch (error) {
			return fail(400, { section: 'financial', error: message(error) });
		}
	},
	identity: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, '/api/traveller/profile/verify-identity', {
				method: 'POST',
				body: JSON.stringify({ faceToken: String(form.get('faceToken') ?? '').trim() })
			});
			return { section: 'identity', saved: true };
		} catch (error) {
			return fail(400, { section: 'identity', error: message(error) });
		}
	}
};

type NameInput = Pick<NameView, 'script' | 'purpose' | 'givenNames' | 'surname' | 'transliterationScheme'> & { id?: string };

async function saveNames(cookies: Parameters<typeof api.call>[0], change: (names: NameInput[]) => NameInput[]) {
	try {
		const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile');
		const names = change(profile.names).map(({ script, purpose, givenNames, surname, transliterationScheme }) => ({ script, purpose, givenNames, surname, transliterationScheme }));
		await api.call(cookies, '/api/traveller/profile/names', { method: 'PUT', body: JSON.stringify(names) });
		return { section: 'names', saved: true };
	} catch (error) {
		return fail(400, { section: 'names', error: message(error) });
	}
}
