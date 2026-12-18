import { fail } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import type { DocumentTypeView, Employer, FinancialDocumentView, HomeAttestationState, NameView, ProfileView, TravellerAttachment } from '#lib/types.js';
import { i18n } from '#lib/i18n.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireAccount(locals);
	const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd);
	const financial = await api.call<FinancialDocumentView[]>(cookies, '/api/traveller/financial').catch(() => []);
	const documentTypes = await api.call<DocumentTypeView[]>(cookies, '/api/traveller/document-types').catch(() => [{ code: 'P', label: 'Passport', travelDocument: true }]);
	const [employer, attestations, unsent] = await Promise.all([
		api.call<{ employer: Employer | null }>(cookies, '/api/traveller/profile/employer').then((r) => r.employer).catch(() => null),
		api.call<HomeAttestationState>(cookies, '/api/traveller/home-attestations').catch(() => null),
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments').catch(() => [] as TravellerAttachment[])
	]);
	// ADR-051 decision 6: profile documents are the uploads kept by type ('*'), not those for one service.
	const profileDocuments = unsent.filter((a) => a.destination === '*');
	// ADR-031: this portal belongs to one member country's traveller service.
	return { profile, financial, documentTypes, employer, attestations, profileDocuments, homeCountry: process.env.HOME_COUNTRY ?? '' };
};

export const actions: Actions = {
	personal: async ({ request, cookies }) => {
		const form = await request.formData();
		const details = {
			givenNames: String(form.get('givenNames') ?? '').trim(),
			surname: String(form.get('surname') ?? '').trim(),
			dateOfBirth: String(form.get('dateOfBirth') ?? ''),
			nationality: String(form.get('nationality') ?? '').trim().toUpperCase(),
			// ADR-030: a non-member national declares that this member is the one they visited last; no proof is asked.
			declaresLatestVisit: form.get('memberVisit') === 'latest',
			// ADR-034: never visited a member; this member is the first one. The destination verifies the traveller itself.
			firstVisit: form.get('memberVisit') === 'first',
			// ADR-061: a residence permit from this member country, checked against its register.
			residencePermitNumber: form.get('memberVisit') === 'resident' ? String(form.get('residencePermitNumber') ?? '').trim().toUpperCase() || null : null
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
	// ADR-028: shared only with destinations whose product asks for it, and only with consent.
	employer: async ({ request, cookies }) => {
		const form = await request.formData();
		const remove = form.get('remove') === '1';
		const employer = remove
			? null
			: {
					organisation: String(form.get('organisation') ?? '').trim(),
					role: String(form.get('role') ?? '').trim(),
					country: String(form.get('country') ?? '').trim().toUpperCase(),
					registrationNumber: String(form.get('registrationNumber') ?? '').trim() || null
				};
		try {
			const result = await api.call<{ informed: string[] }>(cookies, '/api/traveller/profile/employer', { method: 'PUT', body: JSON.stringify({ employer }) });
			return { section: 'employer', saved: true, informed: result.informed };
		} catch (error) {
			return fail(400, { section: 'employer', error: message(error) });
		}
	},
	// ADR-051 decision 6: address and phone; removing them sends nothing to anyone.
	contact: async ({ request, cookies }) => {
		const form = await request.formData();
		const value = (name: string) => String(form.get(name) ?? '').trim() || null;
		const contact = form.get('remove') === '1'
			? null
			: { addressLine1: value('addressLine1'), addressLine2: value('addressLine2'), city: value('city'), region: value('region'), postalCode: value('postalCode'), country: (value('country') ?? '').toUpperCase(), phone: value('phone') };
		try {
			await api.call(cookies, '/api/traveller/profile/contact', { method: 'PUT', body: JSON.stringify({ contact }) });
			return { section: 'contact', saved: true };
		} catch (error) {
			return fail(400, { section: 'contact', error: message(error) });
		}
	},
	fileDelete: async ({ request, cookies }) => {
		const id = String((await request.formData()).get('id') ?? '');
		try {
			await api.call(cookies, `/api/traveller/attachments/${encodeURIComponent(id)}`, { method: 'DELETE' });
			return { section: 'files', saved: true };
		} catch (error) {
			return fail(400, { section: 'files', error: message(error) });
		}
	},
	// ADR-028: ask the home country (the country of nationality) to attest the traveller; optional.
	homeAttestation: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, '/api/traveller/home-attestations', { method: 'POST', body: JSON.stringify({ consentGiven: form.get('consent') === 'on' }) });
			return { section: 'attestation', saved: true };
		} catch (error) {
			return fail(400, { section: 'attestation', error: message(error) });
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
