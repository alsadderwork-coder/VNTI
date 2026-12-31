<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
	import { untrack } from 'svelte';
	import { Briefcase, FolderOpen, Landmark, Languages, MapPin, ScanFace, Stamp, UserRound } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import DocumentViewer from '@vnti/ui/document-viewer.svelte';
	import Select from '@vnti/ui/select.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { alpha2Of, worldCountryOptions } from '@vnti/ui/countries';
	import PhoneField from '#lib/profile/PhoneField.svelte';
	import EmployerFields from '#lib/profile/EmployerFields.svelte';
	import ProfileDocuments from '#lib/profile/ProfileDocuments.svelte';
	import PersonalCard from '#lib/profile/PersonalCard.svelte';
	import IdentityProblem from '#lib/profile/IdentityProblem.svelte';
	import OtherDocumentsCard from '#lib/profile/OtherDocumentsCard.svelte';
	import PassportCard from '#lib/profile/PassportCard.svelte';
	import TravellerCard from '#lib/ui/TravellerCard.svelte';
	import { differing, documentTypes, passportReady, underReview } from '#lib/profile/documents.js';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const profile = $derived(data.profile);
	// Only what the newest check found: an older difference may be corrected by now.
	const lastMatch = $derived(
		profile.evidence.filter((e) => e.kind === 'DocumentDataMatch').sort((x, y) => Date.parse(y.observedAt) - Date.parse(x.observedAt)).slice(0, 1)
	);
	const { t, f, status } = $derived(i18n(data.locale));
	const canVerify = $derived(passportReady(profile) && !underReview(profile));
	const scripts = ['Arab', 'Latn', 'Cyrl', 'Grek', 'Hebr', 'Deva', 'Thai', 'Hani'];
	// ADR-063 (walkthrough item 15): every country field is a drop-down; dates use the calendar; nothing derivable is asked.
	const world = $derived(worldCountryOptions(data.locale));
	const nationality = $derived(profile.registeredNationality ?? profile.personal?.nationality ?? '');
	const scopeWorld = $derived(t('country.scope.world'));
	let profileUploads = $state(untrack(() => data.profileDocuments));
	// Ahmad 22 December 2026: one action row for the whole page. Names and financial files are edited here and saved
	// with the rest; only document uploads (sent at once, as files) and the identity check (the provider's page) act alone.
	type NameRow = { script: string; purpose: string; givenNames: string; surname: string };
	let names = $state<NameRow[]>(untrack(() => data.profile.names.map(({ script, purpose, givenNames, surname }) => ({ script, purpose, givenNames, surname }))));
	let removedFinancial = $state<string[]>([]);
	$effect(() => {
		// After a save the page data is fresh: start again from what the server holds.
		const fresh = data.profile.names;
		untrack(() => {
			names = fresh.map(({ script, purpose, givenNames, surname }) => ({ script, purpose, givenNames, surname }));
			removedFinancial = [];
		});
	});
	const addName = () => (names = [...names, { script: scripts[0], purpose: 'native', givenNames: '', surname: '' }]);
	const docTypes = $derived(documentTypes([...data.homeAsking, ...data.catalogue]));
</script>

<div class="grid gap-4">
	<PageHeader title={t('profile.title')} subtitle={t('profile.lead')} icon={UserRound}>
		{#snippet badges()}<Badge variant={statusVariant(profile.status) as never}>{status(profile.status)}</Badge>{/snippet}
	</PageHeader>

	{#if data.card}
		<a href="/card" aria-label={t('card.open')} class="mx-auto block w-full max-w-sm rounded-[1.35rem] focus-visible:ring-[3px] focus-visible:ring-ring/50 focus-visible:outline-none"><TravellerCard card={data.card} locale={data.locale} /></a>
	{/if}

	{#if underReview(profile)}
		<Alert title={t('profile.underReview.title')}>{t(profile.status === 'DocumentReview' ? 'profile.underReview.document' : 'profile.underReview.body')}</Alert>
	{/if}

	<!-- Ahmad 22 December 2026: one form and one action row, at the bottom, for the whole page. -->
	<form method="POST" action="?/save" enctype="multipart/form-data" class="grid gap-4" use:enhance={() => ({ update }) => update({ reset: false })}>
		<PassportCard {data} {form} history />

		<PersonalCard {data} {form} embedded />

		<OtherDocumentsCard {data} {form} />

		<Card>
			<CardHeader icon={Languages}>
				<CardTitle>{t('profile.names.title')}</CardTitle>
				<CardDescription>{t('profile.names.lead')}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-3">
				{#if form?.section === 'names' && form.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
				<input type="hidden" name="names" value={JSON.stringify(names.filter((n) => n.givenNames.trim() || n.surname.trim()))} />
				{#each names as n, i (i)}
					<div class="grid items-end gap-3 rounded-lg border p-3 sm:grid-cols-2 lg:grid-cols-[repeat(4,minmax(0,1fr))_auto]">
						<Label>{t('profile.names.script')}<Select bind:value={n.script}>{#each scripts as code (code)}<option value={code}>{t(`script.${code}`)}</option>{/each}</Select></Label>
						<Label>{t('profile.names.kind')}<Select bind:value={n.purpose}><option value="native">{t('profile.names.native')}</option><option value="alias">{t('profile.names.alias')}</option><option value="previous">{t('profile.names.previous')}</option></Select></Label>
						<Label>{t('field.givenNames')}<Input bind:value={n.givenNames} dir="auto" /></Label>
						<Label>{t('field.surname')}<Input bind:value={n.surname} dir="auto" /></Label>
						<Button type="button" variant="ghost" onclick={() => (names = names.filter((_, x) => x !== i))}>{t('profile.names.remove')}</Button>
					</div>
				{/each}
				<div><Button type="button" variant="outline" size="sm" onclick={addName}>{t('profile.names.add')}</Button></div>
			</CardContent>
		</Card>


		<!-- ADR-051 decision 6: address and phone, sent only to a country whose service asks for them. -->
		<Card>
			<CardHeader icon={MapPin}>
				<CardTitle>{t('profile.contact.title')}</CardTitle>
				<CardDescription>{t('profile.contact.lead')}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-4 sm:grid-cols-2">
				{#if form?.section === 'contact' && form?.error}<Alert variant="destructive" formError class="sm:col-span-2">{form.error}</Alert>{/if}
				<input type="hidden" name="contactHad" value={profile.contact ? '1' : ''} />
				<Label class="sm:col-span-2">{t('profile.contact.line1')}<Input name="addressLine1" maxlength={120} autocomplete="address-line1" value={profile.contact?.addressLine1 ?? ''} /></Label>
				<Label class="sm:col-span-2">{t('profile.contact.line2')}<Input name="addressLine2" maxlength={120} autocomplete="address-line2" value={profile.contact?.addressLine2 ?? ''} /></Label>
				<Label>{t('profile.contact.city')}<Input name="city" maxlength={80} autocomplete="address-level2" value={profile.contact?.city ?? ''} /></Label>
				<Label>{t('profile.contact.region')}<Input name="region" maxlength={80} autocomplete="address-level1" value={profile.contact?.region ?? ''} /></Label>
				<Label>{t('profile.contact.postalCode')}<Input name="postalCode" maxlength={20} dir="ltr" autocomplete="postal-code" value={profile.contact?.postalCode ?? ''} /></Label>
				<Label>{t('profile.contact.country')}<CountrySelect name="country" value={profile.contact?.country ?? ''} options={world} scopeLabel={scopeWorld} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
				<div class="sm:col-span-2">
					<PhoneField name="phone" value={profile.contact?.phone ?? ''} defaultCountry={alpha2Of(profile.contact?.country ?? nationality) ?? alpha2Of(data.homeNationality)} locale={data.locale} codeLabel={t('phone.code')} numberLabel={t('phone.number')} invalidText={(country) => t('phone.invalid', { country })} />
				</div>
			</CardContent>
		</Card>

		<Card>
			<CardHeader icon={Briefcase}>
				<CardTitle>{t('profile.employer.title')}</CardTitle>
				<CardDescription>{t('profile.employer.lead')}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-4">
				{#if form?.section === 'employer' && form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
				<EmployerFields employer={data.employer} locale={data.locale} />
			</CardContent>
		</Card>

	<Card>
		<CardHeader icon={ScanFace}>
			<CardTitle>{t('profile.identity.title')}</CardTitle>
			<CardDescription>{t('profile.identity.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if data.identityResult}<IdentityProblem text={data.identityResult} registerUrl={data.registerUrl} {t} />{:else if data.identityResult === null && profile.status === 'Active'}<Alert>{t('profile.identity.verified')}</Alert>{/if}
			{#if data.identityCapture}
				<div class="flex flex-wrap items-center justify-between gap-3">
					<p class="text-sm text-muted-foreground">{t('profile.identity.hosted')}</p>
					{#if canVerify}<Button href={data.identityCapture}>{t(profile.status === 'Active' ? 'profile.identity.again' : 'profile.identity.verify')}</Button>{:else}<Button disabled>{t('profile.identity.verify')}</Button>{/if}
				</div>
			{:else}
				<!-- Without a hosted provider (no SIMULATOR_PUBLIC_URL), the capture reference is typed and checked on its own. -->
				<div class="grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto]">
					{#if form?.section === 'identity' && 'error' in form && form.error}<IdentityProblem text={form.error} registerUrl={data.registerUrl} {t} class="col-span-full" />{/if}
					<Label>{t('profile.identity.faceToken')}<Input name="faceToken" placeholder={t('profile.identity.faceTokenPlaceholder')} /></Label>
					<Button type="submit" formaction="?/identity" formnovalidate disabled={!canVerify}>{t('profile.identity.verify')}</Button>
				</div>
				<p class="text-xs text-muted-foreground">{t('profile.identity.testTokens')}</p>
			{/if}
			{#if profile.photos?.length}
				<!-- ADR-076: the photos the officers see. -->
				<div class="grid gap-2">
					<div class="text-sm font-medium">{t('profile.photos.title')}</div>
					<div class="flex flex-wrap gap-3">
						{#each profile.photos as p (p.kind)}
							<figure class="grid w-28 gap-1 text-xs text-muted-foreground">
								<DocumentViewer href={`/files/photos/${p.kind}`} name={t(`profile.photos.${p.kind}`)} mediaType="image/jpeg" {t} variant="ghost" class="h-auto p-0 hover:bg-transparent md:min-h-0">
									<img src={`/files/photos/${p.kind}`} alt="" class="aspect-[3/4] w-28 rounded-lg border bg-muted object-cover" />
								</DocumentViewer>
								<figcaption>{t(`profile.photos.${p.kind}`)}</figcaption>
							</figure>
						{/each}
					</div>
					<p class="text-xs text-muted-foreground">{t('profile.photos.note')}</p>
				</div>
			{/if}
			<!-- The result of a check just made says it already. -->
			{#each profile.status === 'CorrectionRequired' && !data.identityResult ? lastMatch.filter((e) => e.mismatches?.length) : [] as e (e.id)}
				<Alert variant="destructive">{t('profile.identity.mismatch', { fields: differing(e.mismatches ?? []).map((m) => t(`profile.identity.field.${m}` as never)).join(data.locale === 'ar' ? '، ' : ', ') })}</Alert>
			{/each}
			{#if profile.evidence.length}
				<Table columns={[t('profile.evidence.kind'), t('profile.evidence.outcome'), { label: t('profile.evidence.confidence'), end: true }, t('profile.evidence.provider'), t('profile.evidence.when')]}>
						{#each profile.evidence as e (e.id)}
							<tr>
								<td>{status(e.kind)}</td>
								<td><Badge variant={e.outcome === 'Passed' ? 'success' : e.outcome === 'Failed' ? 'destructive' : 'warning'}>{status(e.outcome)}</Badge></td>
								<td class="end">{e.confidence ?? 'n/a'}</td>
								<td>{e.provider}</td>
								<td>{f.dateTime(e.observedAt)}</td>
							</tr>
						{/each}
				</Table>
			{/if}
		</CardContent>
	</Card>

	<Card>
		<CardHeader icon={Landmark}>
			<CardTitle>{t('profile.financial.title')}</CardTitle>
			<CardDescription>{t('profile.financial.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'financial' && form.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
			<Label>{t('profile.financial.upload')}
				<Input type="file" name="financialFile" accept="application/pdf,image/jpeg,image/png" />
			</Label>
			{#each removedFinancial as id (id)}<input type="hidden" name="financialRemove" value={id} />{/each}
			{#if data.financial.length}
				<Table columns={[t('profile.financial.source'), t('profile.financial.type'), { label: t('profile.financial.average'), end: true }, t('profile.financial.checks'), { label: t('ui.actions'), actions: true }]}>
						{#each data.financial as fin (fin.id)}
							<tr class:opacity-50={removedFinancial.includes(fin.id)}>
								<td class="break-words">{fin.fileName}</td>
								<td>{status(fin.documentClass ?? 'Unknown')}</td>
								<td class="end">{fin.assertions?.averageBalance ?? 'n/a'} {fin.assertions?.currency ?? ''}</td>
								<td>
									{#if fin.issues.length === 0}<Badge variant="success">{t('profile.financial.noIssues')}</Badge>{:else}
										{#each fin.issues as i (i.code + i.detail)}<div class="text-xs">{i.detail}</div>{/each}
									{/if}
								</td>
								<td class="actions"><div class="flex gap-2">
									{#if fin.mediaType}<DocumentViewer href={`/files/financial/${fin.id}`} name={fin.fileName} mediaType={fin.mediaType} {t} />{/if}
									{#if removedFinancial.includes(fin.id)}
										<Button type="button" variant="ghost" size="sm" onclick={() => (removedFinancial = removedFinancial.filter((x) => x !== fin.id))}>{t('profile.financial.undo')}</Button>
									{:else}
										<Button type="button" variant="outline" size="sm" onclick={() => (removedFinancial = [...removedFinancial, fin.id])}>{t('profile.financial.delete')}</Button>
									{/if}
								</div></td>
							</tr>
						{/each}
				</Table>
			{/if}
		</CardContent>
	</Card>
	<!-- ADR-051 decision 6: documents kept in the profile by type and reused by later applications; each country gets its own copy. -->
	<Card>
		<CardHeader icon={FolderOpen} id="documents">
			<CardTitle>{t('profile.files.title')}</CardTitle>
			<CardDescription>{t('profile.files.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-3">
			<ProfileDocuments types={docTypes} bind:uploads={profileUploads} chosen={data.chosenCountries} locale={data.locale} {t} />
		</CardContent>
	</Card>

		<div class="sticky bottom-3 z-10 flex flex-wrap items-center gap-3 rounded-xl border bg-background/90 p-3 backdrop-blur">
			<Button type="submit" size="lg">{t('profile.save')}</Button>
			{#if form?.section === 'profile' && form.saved}<span class="text-sm text-success">{t('profile.saved')}</span>{/if}
			{#if form?.section === 'profile' && 'informed' in form && form.informed?.length}<span class="text-sm text-muted-foreground">{t('profile.employer.informed', { destinations: form.informed.join(', ') })}</span>{/if}
		</div>
	</form>
</div>
