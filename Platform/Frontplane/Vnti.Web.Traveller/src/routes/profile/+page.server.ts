import { fail } from '@sveltejs/kit';
import { api } from '#lib/server/api.js';
import { message } from '@vnti/bff';
import { onSessionEnd, requireAccount } from '#lib/server/guard.js';
import { cities } from '#lib/server/cities.js';
import { members as loadMembers } from '#lib/server/members.js';
import * as profileActions from '#lib/server/profile-actions.js';
import { captureUrl, registerUrl, takeIdentityResult } from '#lib/server/capture.js';
import { homeApprovalAsking } from '#lib/profile/documents.js';
import type { CatalogueItem, CombinedCard, DocumentTypeView, Employer, FinancialDocumentView, FirstApprovalPreview, ProfileView, SubmissionView, TravellerAttachment } from '#lib/types.js';
import type { Actions, PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	requireAccount(locals, url);
	const profile = await api.call<ProfileView>(cookies, '/api/traveller/profile').catch(onSessionEnd);
	const [financial, documentTypes, employer, unsent, { members, home }, catalogue, submissions, firstApproval, card, cityLists] = await Promise.all([
		api.call<FinancialDocumentView[]>(cookies, '/api/traveller/financial').catch(() => [] as FinancialDocumentView[]),
		api.call<DocumentTypeView[]>(cookies, '/api/traveller/document-types').catch(() => [{ code: 'P', label: 'Passport', travelDocument: true }]),
		api.call<{ employer: Employer | null }>(cookies, '/api/traveller/profile/employer').then((r) => r.employer).catch(() => null),
		api.call<TravellerAttachment[]>(cookies, '/api/traveller/attachments').catch(() => [] as TravellerAttachment[]),
		loadMembers(),
		api.anonymous<CatalogueItem[]>('/catalogue').then((r) => (r.ok ? r.body : [])),
		api.call<SubmissionView[]>(cookies, '/api/traveller/submissions').catch(() => [] as SubmissionView[]),
		api.call<FirstApprovalPreview>(cookies, '/api/traveller/submissions/first-approval').catch(() => null),
		// ADR-096: the card stands on the profile too, once it is issued.
		api.call<CombinedCard>(cookies, '/api/traveller/card').catch(() => null),
		cities()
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
		card: card?.card ? card : null,
		financial: financial.filter((f) => f.method !== 'open-banking'),
		cities: cityLists,
		documentTypes,
		employer,
		profileDocuments,
		catalogue,
		homeAsking: homeApprovalAsking(firstApproval),
		chosenCountries,
		homeCountry: home,
		homeNationality,
		// ADR-063: nationalities of the other members; their citizens hold their profile with their own country.
		otherMemberNationalities: members.filter((m) => m.country !== home).map((m) => m.nationality),
		// Ahmad 22 December 2026: the identity check runs on the provider's hosted page and comes back here.
		identityCapture: captureUrl(url.origin, '/profile'),
		identityResult: takeIdentityResult(cookies),
		registerUrl: registerUrl(profile)
	};
};

export const actions: Actions = {
	save: profileActions.saveProfile,
	personal: profileActions.savePersonal,
	document: profileActions.saveDocument,
	documentRemove: profileActions.removeDocument,
	nameAdd: profileActions.addName,
	nameRemove: profileActions.removeName,
	financialUpload: profileActions.uploadFinancial,
	financialDelete: profileActions.deleteFinancial,
	employer: profileActions.saveEmployer,
	contact: profileActions.saveContact,
	fileDelete: profileActions.deleteFile,
	identity: profileActions.verifyIdentity
};
