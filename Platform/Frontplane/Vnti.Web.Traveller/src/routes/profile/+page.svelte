<script lang="ts">
	import { untrack } from 'svelte';
	import { BookUser, Briefcase, FolderOpen, Landmark, Languages, MapPin, ScanFace, Stamp, UserRound } from '@lucide/svelte';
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
	import Select from '@vnti/ui/select.svelte';
	import DatePicker from '@vnti/ui/date-picker.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { alpha2Of, worldCountryOptions } from '@vnti/ui/countries';
	import PhoneField from '#lib/profile/PhoneField.svelte';
	import { occupationGroups } from '#lib/profile/occupations.js';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const profile = $derived(data.profile);
	const { t, f, status } = $derived(i18n(data.locale));
	const activeDocument = $derived(profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P'));
	const typeLabel = (code: string) => data.documentTypes.find((t) => t.code === code)?.label ?? code;
	const scripts = ['Arab', 'Latn', 'Cyrl', 'Grek', 'Hebr', 'Deva', 'Thai', 'Hani'];
	// ADR-063 (walkthrough item 15): every country field is a drop-down; dates use the calendar; nothing derivable is asked.
	const today = new Date().toISOString().slice(0, 10);
	const tomorrow = new Date(Date.now() + 86_400_000).toISOString().slice(0, 10);
	const world = $derived(worldCountryOptions(data.locale));
	// A member's citizen holds the profile with their own country, so other members' nationalities are not offered.
	const nationalityOptions = $derived(world.filter((c) => !data.otherMemberNationalities.includes(c.code)));
	const lockedNationality = $derived(profile.registeredNationality ?? null);
	let nationality = $state(untrack(() => data.profile.registeredNationality ?? data.profile.personal?.nationality ?? ''));
	const nonMember = $derived(!!nationality && nationality !== data.homeNationality);
	// ADR-061: a resident of this country declares the permit; the register is checked when the details are saved.
	let resident = $state(untrack(() => data.profile.vettingBasis === 'resident'));
	const scopeWorld = $derived(t('country.scope.world'));
</script>

<div class="grid gap-6">
	<PageHeader title={t('profile.title')} subtitle={t('profile.lead')} icon={UserRound}>
		{#snippet badges()}<Badge variant={statusVariant(profile.status) as never}>{status(profile.status)}</Badge>{/snippet}
	</PageHeader>

	{#if profile.status === 'DuplicateReview' || profile.status === 'ContinuityReview'}
		<Alert title={t('profile.underReview.title')}>{t('profile.underReview.body')}</Alert>
	{/if}

	<Card>
		<CardHeader icon={UserRound}>
			<CardTitle>{t('profile.personal.title')}</CardTitle>
			<CardDescription>{t('profile.personal.lead')}</CardDescription>
		</CardHeader>
		<CardContent>
			<form method="POST" action="?/personal" class="grid gap-4 sm:grid-cols-2">
				{#if form?.section === 'personal' && form.error}<Alert variant="destructive" class="sm:col-span-2">{form.error}</Alert>{/if}
				{#if form?.section === 'personal' && form.saved}<Alert class="sm:col-span-2">{t('profile.saved')}</Alert>{/if}
				<Label>{t('field.givenNames')}<Input name="givenNames" required value={profile.personal?.givenNames ?? ''} /></Label>
				<Label>{t('field.surname')}<Input name="surname" required value={profile.personal?.surname ?? ''} /></Label>
				<Label>{t('field.dateOfBirth')}<DatePicker name="dateOfBirth" required min="1900-01-01" max={today} locale={data.locale} placeholder={t('date.choose')} value={profile.personal?.dateOfBirth ?? ''} /></Label>
				<Label>{t('field.nationality')}
					<CountrySelect name="nationality" required bind:value={nationality} options={nationalityOptions} locked={!!lockedNationality} scopeLabel={lockedNationality ? t('profile.personal.nationalityLocked') : scopeWorld} placeholder={t('country.search')} noResults={t('country.none')} />
				</Label>
				{#if nonMember}
					<!-- ADR-063: no visit question. A resident declares the permit; anyone else is partially verified until a border confirms them in person (ADR-061). -->
					<div class="grid gap-2 text-sm sm:col-span-2">
						<label class="flex items-start gap-2"><input type="checkbox" name="resident" bind:checked={resident} class="mt-0.5" /><span>{t('profile.personal.residentCheck', { country: data.homeCountry || '?' })}</span></label>
						{#if resident}
							<Label class="ms-6 max-w-sm">{t('profile.personal.permitNumber')}<Input name="residencePermitNumber" required minlength={4} maxlength={30} autocomplete="off" /></Label>
							<p class="ms-6 text-xs text-muted-foreground">{t('profile.personal.permitHint', { country: data.homeCountry || '?' })}</p>
						{:else}
							<p class="ms-6 text-xs text-muted-foreground">{t('profile.personal.notResidentHint', { country: data.homeCountry || '?' })}</p>
						{/if}
					</div>
				{/if}
				{#if profile.residence}
					<Alert class="sm:col-span-2" title={t('profile.personal.residenceTitle')}>{t('profile.personal.residenceBody', { number: profile.residence.permitNumberMasked, date: f.date(profile.residence.validUntil) })}</Alert>
				{/if}
				<div class="sm:col-span-2"><Button type="submit">{t('profile.personal.save')}</Button></div>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardHeader icon={BookUser}>
			<CardTitle>{t('profile.documents.title')}</CardTitle>
			<CardDescription>{t('profile.documents.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if profile.documents.length}
				<Table columns={['type', 'number', 'issuer', 'expires', 'chip', 'status'].map((k) => t(`profile.documents.${k}`))}>
						{#each profile.documents as doc (doc.id)}
							<tr>
								<td>{typeLabel(doc.documentType)}</td>
								<td class="font-mono"><span dir="ltr">{doc.numberMasked}</span></td>
								<td>{doc.issuingCountry}</td>
								<td>{f.date(doc.expiresOn)}</td>
								<td>{status(doc.chipStatus)}</td>
								<td><Badge variant={statusVariant(doc.status) as never}>{status(doc.status)}</Badge></td>
							</tr>
						{/each}
				</Table>
			{/if}
			<form method="POST" action="?/document" class="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
				{#if form?.section === 'document' && form.error}<Alert variant="destructive" class="sm:col-span-full">{form.error}</Alert>{/if}
				<Label>{t('profile.documents.documentType')}<Select name="documentType">{#each data.documentTypes as t (t.code)}<option value={t.code}>{t.label}</option>{/each}</Select></Label>
				<Label>{t('profile.documents.issuingState')}<CountrySelect name="issuingCountry" required value={nationality} options={world} scopeLabel={scopeWorld} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
				<Label>{t('profile.documents.documentNumber')}<Input name="number" required /></Label>
				<Label>{t('profile.documents.expiryDate')}<DatePicker name="expiresOn" required min={tomorrow} locale={data.locale} placeholder={t('date.choose')} /></Label>
				<div class="sm:col-span-full">
					<Button type="submit" variant={activeDocument ? 'outline' : 'default'}>{t('profile.documents.add')}</Button>
				</div>
			</form>
			<p class="text-xs text-muted-foreground">{t('profile.documents.testNumbers')}</p>
		</CardContent>
	</Card>

	<Card>
		<CardHeader icon={Languages}>
			<CardTitle>{t('profile.names.title')}</CardTitle>
			<CardDescription>{t('profile.names.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'names' && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if profile.names.length}
				<Table columns={[t('profile.names.name'), t('profile.names.script'), t('profile.names.kind'), { label: t('ui.actions'), actions: true }]}>
						{#each profile.names as n (n.id)}
							<tr>
								<td><bdi>{n.givenNames} {n.surname}</bdi></td>
								<td>{t(`script.${n.script}`)}</td>
								<td>{t(`purpose.${n.purpose}`)}</td>
								<td class="actions"><form method="POST" action="?/nameRemove" class="flex"><input type="hidden" name="id" value={n.id} /><Button type="submit" size="sm" variant="outline">{t('profile.names.remove')}</Button></form></td>
							</tr>
						{/each}
				</Table>
			{/if}
			<form method="POST" action="?/nameAdd" class="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
				<Label>{t('profile.names.script')}<Select name="script">{#each scripts as code (code)}<option value={code}>{t(`script.${code}`)}</option>{/each}</Select></Label>
				<Label>{t('profile.names.kind')}<Select name="purpose"><option value="native">{t('profile.names.native')}</option><option value="alias">{t('profile.names.alias')}</option><option value="previous">{t('profile.names.previous')}</option></Select></Label>
				<Label>{t('field.givenNames')}<Input name="givenNames" required dir="auto" /></Label>
				<Label>{t('field.surname')}<Input name="surname" required dir="auto" /></Label>
				<div class="flex items-end"><Button type="submit" variant="outline">{t('profile.names.add')}</Button></div>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardHeader icon={ScanFace}>
			<CardTitle>{t('profile.identity.title')}</CardTitle>
			<CardDescription>{t('profile.identity.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			<form method="POST" action="?/identity" class="grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto]">
				{#if form?.section === 'identity' && form.error}<Alert variant="destructive" class="col-span-full">{form.error}</Alert>{/if}
				<Label>{t('profile.identity.faceToken')}<Input name="faceToken" required placeholder={t('profile.identity.faceTokenPlaceholder')} /></Label>
				<Button type="submit" disabled={!activeDocument}>{t('profile.identity.verify')}</Button>
			</form>
			<p class="text-xs text-muted-foreground">{t('profile.identity.testTokens')}</p>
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
			{#if form?.section === 'financial' && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			<form method="POST" action="?/financialUpload" enctype="multipart/form-data" class="grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto]">
				<Label>{t('profile.financial.upload')}
					<Input type="file" name="file" accept="application/pdf,image/jpeg,image/png" required />
				</Label>
				<Button type="submit">{t('profile.financial.uploadButton')}</Button>
			</form>
			{#if data.financial.length}
				<Table columns={[t('profile.financial.source'), t('profile.financial.type'), { label: t('profile.financial.average'), end: true }, t('profile.financial.checks'), { label: t('ui.actions'), actions: true }]}>
						{#each data.financial as fin (fin.id)}
							<tr>
								<td class="break-words">{fin.fileName}</td>
								<td>{status(fin.documentClass ?? 'Unknown')}</td>
								<td class="end">{fin.assertions?.averageBalance ?? 'n/a'} {fin.assertions?.currency ?? ''}</td>
								<td>
									{#if fin.issues.length === 0}<Badge variant="success">{t('profile.financial.noIssues')}</Badge>{:else}
										{#each fin.issues as i (i.code + i.detail)}<div class="text-xs">{i.detail}</div>{/each}
									{/if}
								</td>
								<td class="actions">
									<form method="POST" action="?/financialDelete" class="flex"><input type="hidden" name="id" value={fin.id} /><Button type="submit" variant="outline" size="sm">{t('profile.financial.delete')}</Button></form>
								</td>
							</tr>
						{/each}
				</Table>
			{/if}
		</CardContent>
	</Card>
	<Card>
		<CardHeader icon={Briefcase}>
			<CardTitle>{t('profile.employer.title')}</CardTitle>
			<CardDescription>{t('profile.employer.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'employer' && form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if form?.section === 'employer' && 'informed' in form && form.informed?.length}<Alert>{t('profile.employer.informed', { destinations: form.informed.join(', ') })}</Alert>{/if}
			<form method="POST" action="?/employer" class="grid gap-4 sm:grid-cols-2">
				<Label>{t('profile.employer.organisation')}<Input name="organisation" required maxlength={200} value={data.employer?.organisation ?? ''} /></Label>
				<Label>{t('profile.employer.role')}
					<Select name="role" required value={data.employer?.role ?? ''}>
						<option value="" disabled>{t('profile.employer.rolePlaceholder')}</option>
						{#each occupationGroups as g (g)}<option value={g}>{t(`occupation.${g}`)}</option>{/each}
					</Select>
				</Label>
				<Label class="sm:col-span-2">{t('profile.employer.country')}<CountrySelect name="country" required value={data.employer?.country ?? ''} options={world} scopeLabel={scopeWorld} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
				<div class="flex gap-2 sm:col-span-2">
					<Button type="submit">{t('profile.employer.save')}</Button>
				</div>
			</form>
			{#if data.employer}
				<form method="POST" action="?/employer"><input type="hidden" name="remove" value="1" /><Button type="submit" variant="outline" size="sm">{t('profile.employer.remove')}</Button></form>
			{/if}
		</CardContent>
	</Card>

	<!-- ADR-051 decision 6: address and phone, sent only to a country whose service asks for them. -->
	<Card>
		<CardHeader icon={MapPin}>
			<CardTitle>{t('profile.contact.title')}</CardTitle>
			<CardDescription>{t('profile.contact.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'contact' && form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if form?.section === 'contact' && form?.saved}<Alert>{t('profile.saved')}</Alert>{/if}
			<form method="POST" action="?/contact" class="grid gap-4 sm:grid-cols-2">
				<Label class="sm:col-span-2">{t('profile.contact.line1')}<Input name="addressLine1" required maxlength={120} autocomplete="address-line1" value={profile.contact?.addressLine1 ?? ''} /></Label>
				<Label class="sm:col-span-2">{t('profile.contact.line2')}<Input name="addressLine2" maxlength={120} autocomplete="address-line2" value={profile.contact?.addressLine2 ?? ''} /></Label>
				<Label>{t('profile.contact.city')}<Input name="city" required maxlength={80} autocomplete="address-level2" value={profile.contact?.city ?? ''} /></Label>
				<Label>{t('profile.contact.region')}<Input name="region" maxlength={80} autocomplete="address-level1" value={profile.contact?.region ?? ''} /></Label>
				<Label>{t('profile.contact.postalCode')}<Input name="postalCode" maxlength={20} dir="ltr" autocomplete="postal-code" value={profile.contact?.postalCode ?? ''} /></Label>
				<Label>{t('profile.contact.country')}<CountrySelect name="country" required value={profile.contact?.country ?? ''} options={world} scopeLabel={scopeWorld} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
				<div class="sm:col-span-2">
					<PhoneField name="phone" required value={profile.contact?.phone ?? ''} defaultCountry={alpha2Of(profile.contact?.country ?? nationality) ?? alpha2Of(data.homeNationality)} locale={data.locale} codeLabel={t('phone.code')} numberLabel={t('phone.number')} invalidText={(country) => t('phone.invalid', { country })} />
				</div>
				<div class="sm:col-span-2"><Button type="submit">{t('profile.contact.save')}</Button></div>
			</form>
			{#if profile.contact}
				<form method="POST" action="?/contact"><input type="hidden" name="remove" value="1" /><Button type="submit" variant="outline" size="sm">{t('profile.contact.remove')}</Button></form>
			{/if}
		</CardContent>
	</Card>

	<!-- ADR-051 decision 6: documents kept in the profile by type and reused by later applications; each country gets its own copy. -->
	<Card>
		<CardHeader icon={FolderOpen}>
			<CardTitle>{t('profile.files.title')}</CardTitle>
			<CardDescription>{t('profile.files.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-3">
			{#if form?.section === 'files' && form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#each data.profileDocuments as doc (doc.id)}
				<div class="flex flex-wrap items-center justify-between gap-2 rounded-lg border p-3 text-sm">
					<span class="min-w-0"><span class="font-medium">{doc.requirementCode}</span> · <span dir="auto" class="break-all">{doc.fileName}</span> <span class="text-xs text-muted-foreground">{f.dateTime(doc.uploadedAt)}</span></span>
					<form method="POST" action="?/fileDelete"><input type="hidden" name="id" value={doc.id} /><Button type="submit" variant="ghost" size="sm">{t('profile.files.delete')}</Button></form>
				</div>
			{:else}
				<p class="text-sm text-muted-foreground">{t('profile.files.none')}</p>
			{/each}
		</CardContent>
	</Card>

	{#if data.attestations}
		{@const att = data.attestations}
		{@const latest = att.requests[0]}
		<Card>
			<CardHeader icon={Stamp}>
				<CardTitle>{t('profile.attestation.title')}</CardTitle>
				<CardDescription>{t('profile.attestation.lead')}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-4 text-sm">
				{#if form?.section === 'attestation' && form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
				{#each att.requests as r (r.id)}
					<div class="flex flex-wrap items-center justify-between gap-2 rounded-lg border p-3">
						<span>{r.homeCountry} · {f.dateTime(r.requestedAt)}{r.forCurrentPassport ? '' : ` · ${t('profile.attestation.oldPassport')}`}</span>
						<span class="flex items-center gap-2">
							{#if r.expiresAt && r.status === 'Issued'}<span class="text-xs text-muted-foreground">{t('card.until', { when: f.date(r.expiresAt) })}</span>{/if}
							<Badge variant={statusVariant(r.status) as never}>{status(r.status)}</Badge>
						</span>
						{#if r.reason}<p class="w-full text-xs text-muted-foreground">{r.reason}</p>{/if}
					</div>
				{/each}
				{#if !att.offer.available}
					<p class="text-muted-foreground">{t('profile.attestation.notOffered', { nationality: att.offer.nationality || '?' })}</p>
				{:else if !latest || !latest.forCurrentPassport || latest.status === 'Refused' || latest.status === 'Revoked' || (latest.expiresAt && new Date(latest.expiresAt) < new Date())}
					<form method="POST" action="?/homeAttestation" class="grid gap-3">
						<p class="text-muted-foreground">{t('profile.attestation.offer', { country: att.offer.homeCountry ?? '' })}</p>
						<label class="flex items-start gap-2"><input type="checkbox" name="consent" required class="mt-0.5" /><span>{t('profile.attestation.consent', { country: att.offer.homeCountry ?? '' })}</span></label>
						<div><Button type="submit" variant="outline" disabled={!activeDocument}>{t('profile.attestation.request')}</Button></div>
					</form>
				{/if}
			</CardContent>
		</Card>
	{/if}
</div>
