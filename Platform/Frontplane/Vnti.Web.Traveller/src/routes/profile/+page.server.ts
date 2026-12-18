import { fail } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { members as loadMembers } from '#lib/server/members.js';
import * as profileActions from '#lib/server/profile-actions.js';
import type { CatalogueItem, DocumentTypeView, Employer, FinancialDocumentView, HomeAttestationState, ProfileView, SubmissionView, TravellerAttachment } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies }) => {
	requireAccount(locals);
	const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd);
	const [financial, documentTypes, employer, attestations, unsent, { members, home }, catalogue, submissions] = await Promise.all([
		api.call<FinancialDocumentView[]>(cookies, '/api/traveller/financial').catch(() => [] as FinancialDocumentView[]),
		api.call<DocumentTypeView[]>(cookies, '/api/traveller/document-types').catch(() => [{ code: 'P', label: 'Passport', travelDocument: true }]),
		api.call<{ employer: Employer | null }>(cookies, '/api/traveller/profile/employer').then((r) => r.employer).catch(() => null),
		api.call<HomeAttestationState>(cookies, '/api/traveller/home-attestations').catch(() => null),
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments').catch(() => [] as TravellerAttachment[]),
		loadMembers(),
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(() => [] as SubmissionView[])
	]);
	// ADR-063 (walkthrough item 17): the countries of the open application decide which document types are required.
	const open = submissions.find((s) => s.open);
	const chosenCountries = open ? [...new Set(open.applications.map((a) => a.destination))] : [];
	// ADR-051 decision 6: profile documents are the uploads kept by type ('*'), not those for one service.
	const profileDocuments = unsent.filter((a) => a.destination === '*');
	const homeNationality = members.find((m) => m.country === home)?.nationality ?? '';
	// ADR-031: this portal belongs to one member country's traveller service.
	return {
		profile,
		financial: financial.filter((f) => f.method !== 'open-banking'),
		documentTypes,
		employer,
		attestations,
		profileDocuments,
		catalogue,
		chosenCountries,
		homeCountry: home,
		homeNationality,
		// ADR-063: nationalities of the other members; their citizens hold their profile with their own country.
		otherMemberNationalities: members.filter((m) => m.country !== home).map((m) => m.nationality)
	};
};

export const actions: Actions = {
	personal: profileActions.savePersonal,
	document: profileActions.saveDocument,
	nameAdd: profileActions.addName,
	nameRemove: profileActions.removeName,
	financialUpload: profileActions.uploadFinancial,
	financialDelete: profileActions.deleteFinancial,
	employer: profileActions.saveEmployer,
	contact: profileActions.saveContact,
	fileDelete: profileActions.deleteFile,
	identity: profileActions.verifyIdentity,
	// ADR-028: ask the home country (the country of nationality) to attest the traveller; optional.
	homeAttestation: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, '/api/traveller/home-attestations', { method: 'POST', body: JSON.stringify({ consentGiven: form.get('consent') === 'on' }) });
			return { section: 'attestation', saved: true };
		} catch (error) {
			return fail(400, { section: 'attestation', error: message(error) });
		}
	}
};
