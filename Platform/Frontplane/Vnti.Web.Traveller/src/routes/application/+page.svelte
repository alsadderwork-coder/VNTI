<!--
	ADR-063 (walkthrough item 18): the one guided flow for a new application. Until it is submitted the traveller sees
	only this flow (plus language, sign out, help, member-country information and "Your data"); after submission the
	application page opens, where payment follows.
-->
<script lang="ts">
	import { untrack } from 'svelte';
	import { Check, ChevronLeft, ChevronRight, Globe2, ListChecks, ScanFace, Send, UserRound } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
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
	import Select, { selectClass } from '@vnti/ui/select.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { worldCountryOptions } from '@vnti/ui/countries';
	import ApplicantFormView, { formFor } from '@vnti/ui/applicant-form.svelte';
	import PersonalCard from '#lib/profile/PersonalCard.svelte';
	import PassportCard from '#lib/profile/PassportCard.svelte';
	import ProfileDocuments from '#lib/profile/ProfileDocuments.svelte';
	import { documentTypes } from '#lib/profile/documents.js';
	import { occupationGroups } from '#lib/profile/occupations.js';
	import { feeLabel, indicativeTotal, text } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { CatalogueItem } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, country, locale } = $derived(i18n(data.locale));
	const stepKeys = ['details', 'countries', 'requirements', 'identity', 'review'] as const;
	const icons = { details: UserRound, countries: Globe2, requirements: ListChecks, identity: ScanFace, review: Send };
	const index = $derived(stepKeys.indexOf(data.step));
	const key = (item: CatalogueItem) => `${item.destination}:${item.productCode}`;
	const chosenItems = $derived(data.offered.filter((i) => data.chosen.includes(i.destination)));
	let picked = $state<string[]>(untrack(() => [...data.chosen]));
	let uploads = $state(untrack(() => data.uploads));
	let expedite = $state<Record<string, boolean>>({});
	const docTypes = $derived(documentTypes(data.offered, data.chosen));
	const employerNeeded = $derived(chosenItems.some((i) => i.publication.identity?.employer));
	const world = $derived(worldCountryOptions(data.locale));
	const inputType = (kind: string) => (kind === 'number' ? 'number' : kind === 'date' ? 'date' : 'text');
	const fa = $derived(data.firstApproval);
	const needsCheck = $derived(new Set(fa?.needsInPersonCheck ?? []));
	const hostMissing = $derived(fa?.kind === 'primary' && !data.chosen.includes(fa.country ?? ''));
	const reachable = (i: number) => i <= stepKeys.findIndex((s) => !data.done[s]) || stepKeys.every((s, j) => j >= i || data.done[s]);
</script>

<div class="grid gap-6">
	<PageHeader title={t('flow.title')} subtitle={t('flow.lead')} icon={ListChecks} />

	<!-- The steps. A later one opens once the earlier ones are complete; going back is always possible. -->
	<ol class="grid gap-2 sm:grid-cols-5" aria-label={t('flow.steps')}>
		{#each stepKeys as s, i (s)}
			{@const Icon = icons[s]}
			{@const current = s === data.step}
			<li>
				<a
					href={reachable(i) ? `/application?step=${s}` : undefined}
					aria-current={current ? 'step' : undefined}
					class="flex items-center gap-2 rounded-xl border p-3 text-sm transition-colors {current ? 'border-primary bg-primary/5 font-medium' : reachable(i) ? 'hover:border-primary/40' : 'pointer-events-none opacity-50'}"
				>
					<span class="flex size-7 shrink-0 items-center justify-center rounded-full {data.done[s] ? 'bg-success text-success-foreground' : current ? 'bg-primary text-primary-foreground' : 'bg-muted text-muted-foreground'}">
						{#if data.done[s]}<Check class="size-4" />{:else}<Icon class="size-4" />{/if}
					</span>
					<span class="min-w-0"><span class="block text-xs text-muted-foreground">{t('flow.stepN', { n: i + 1 })}</span>{t(`flow.step.${s}`)}</span>
				</a>
			</li>
		{/each}
	</ol>

	{#if form && 'error' in form && form.error && ['countries', 'answers', 'review'].includes(form.section ?? '')}<Alert variant="destructive">{form.error}</Alert>{/if}

	{#if data.step === 'details'}
		<PersonalCard {data} {form} />
		<PassportCard {data} {form} />
	{:else if data.step === 'countries'}
		<form method="POST" action="?/countries" class="grid gap-4">
			<Card>
				<CardHeader icon={Globe2}>
					<CardTitle>{t('flow.countries.title')}</CardTitle>
					<CardDescription>{fa?.kind === 'home' ? t('apply.first.home', { country: country(fa.country ?? '') }) : fa?.kind === 'primary' ? t('apply.first.host', { country: country(fa.country ?? '') }) : t('flow.countries.lead')}</CardDescription>
				</CardHeader>
				<CardContent class="grid gap-2 sm:grid-cols-2">
					{#each data.offered as item (key(item))}
						<label class="flex cursor-pointer items-start gap-3 rounded-xl border p-3 transition-colors has-[:checked]:border-primary has-[:checked]:bg-primary/5" class:opacity-50={needsCheck.has(item.destination)}>
							<input type="checkbox" name="country" value={item.destination} bind:group={picked} class="mt-1" disabled={needsCheck.has(item.destination)} />
							<span class="grid min-w-0 gap-1">
								<span class="font-medium">{country(item.destination)}</span>
								<span class="text-xs text-muted-foreground">{item.name} · {t('apply.validDays', { days: item.publication.validityDays })}</span>
								<span class="text-xs">{item.publication.paymentRequired === false ? t('flow.noFee') : f.money(indicativeTotal(item, false, data.nationality), item.publication.currency)}</span>
								{#if needsCheck.has(item.destination)}<Badge variant="warning">{t('apply.inPerson.badge')}</Badge>{/if}
							</span>
						</label>
					{:else}
						<Alert>{t('apply.noProducts')}</Alert>
					{/each}
				</CardContent>
			</Card>
			<div class="flex flex-wrap justify-between gap-2">
				<Button href="/application?step=details" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('flow.back')}</Button>
				<Button type="submit" disabled={picked.length === 0}>{t('flow.continue')}<ChevronRight class="size-4 rtl:rotate-180" /></Button>
			</div>
		</form>
	{:else if data.step === 'requirements'}
		<Card>
			<CardHeader>
				<CardTitle>{t('flow.docs.title')}</CardTitle>
				<CardDescription>{t('flow.docs.lead', { countries: data.chosen.map(country).join(', ') })}</CardDescription>
			</CardHeader>
			<CardContent>
				{#if docTypes.length}
					<ProfileDocuments types={docTypes} bind:uploads chosen={data.chosen} locale={data.locale} {t} {country} />
				{:else}
					<p class="text-sm text-muted-foreground">{t('flow.docs.none')}</p>
				{/if}
			</CardContent>
		</Card>

		{#if employerNeeded}
			<Card>
				<CardHeader><CardTitle>{t('profile.employer.title')}</CardTitle><CardDescription>{t('flow.employer.lead')}</CardDescription></CardHeader>
				<CardContent>
					{#if form?.section === 'employer' && 'error' in form && form.error}<Alert variant="destructive" class="mb-3">{form.error}</Alert>{/if}
					<form method="POST" action="?/employer" class="grid gap-4 sm:grid-cols-2">
						<Label>{t('profile.employer.organisation')}<Input name="organisation" required maxlength={200} value={data.employer?.organisation ?? ''} /></Label>
						<Label>{t('profile.employer.role')}
							<Select name="role" required value={data.employer?.role ?? ''}>
								<option value="" disabled>{t('profile.employer.rolePlaceholder')}</option>
								{#each occupationGroups as g (g)}<option value={g}>{t(`occupation.${g}`)}</option>{/each}
							</Select>
						</Label>
						<Label class="sm:col-span-2">{t('profile.employer.country')}<CountrySelect name="country" required value={data.employer?.country ?? ''} options={world} scopeLabel={t('country.scope.world')} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
						<div><Button type="submit" variant="outline">{t('profile.employer.save')}</Button></div>
					</form>
				</CardContent>
			</Card>
		{/if}

		<!-- The questions and the form each chosen country asks; kept until the application is submitted. -->
		<form method="POST" action="?/answers" class="grid gap-4">
			{#each chosenItems as item (key(item))}
				{@const lang = item.publication.defaultLanguage}
				{@const applicantForm = formFor(item.publication.forms, data.nationality)}
				{@const saved = data.answers[key(item)] ?? {}}
				{#if item.publication.questions.length || applicantForm?.layout}
					<Card>
						<CardHeader><CardTitle>{country(item.destination)}</CardTitle><CardDescription>{t('flow.questions.lead')}</CardDescription></CardHeader>
						<CardContent class="grid gap-4">
							<div class="grid gap-4 sm:grid-cols-2">
								{#each item.publication.questions as q (q.id)}
									<Label>{text(q.labels, locale, lang) || q.label}{q.required ? '' : ` ${t('apply.optional')}`}
										{#if q.kind === 'choice'}
											<select name={`${key(item)}:${q.id}`} required={q.required} class={selectClass} value={saved[q.id] ?? ''}>
												<option value="">{t('apply.choose')}</option>
												{#each item.publication.lookups?.[q.lookup ?? ''] ?? [] as o (o.code)}<option value={o.code}>{text(o.label, locale, lang)}</option>{/each}
											</select>
										{:else}
											<Input name={`${key(item)}:${q.id}`} type={inputType(q.kind)} required={q.required} value={saved[q.id] ?? ''} />
										{/if}
									</Label>
								{/each}
							</div>
							{#if applicantForm?.layout}
								<ApplicantFormView layout={applicantForm.layout} language={locale} defaultLanguage={lang ?? 'en'} lookups={item.publication.lookups} namePrefix={`${key(item)}:`} values={saved} chooseLabel={t('apply.choose')} />
							{/if}
						</CardContent>
					</Card>
				{/if}
			{/each}
			{#if data.missingDocs.length}
				<Alert variant="destructive" title={t('apply.docs.missing')}>
					{#each data.missingDocs as m (m.country + m.requirement.code)}<div>{country(m.country)}: {text(m.requirement.label, locale, m.defaultLanguage) || m.requirement.code}</div>{/each}
				</Alert>
			{/if}
			<div class="flex flex-wrap justify-between gap-2">
				<Button href="/application?step=countries" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('flow.back')}</Button>
				<Button type="submit">{t('flow.continue')}<ChevronRight class="size-4 rtl:rotate-180" /></Button>
			</div>
		</form>
	{:else if data.step === 'identity'}
		<Card>
			<CardHeader icon={ScanFace}><CardTitle>{t('flow.identity.title')}</CardTitle><CardDescription>{t('profile.identity.lead')}</CardDescription></CardHeader>
			<CardContent class="grid gap-4">
				{#if data.done.identity}
					<Alert title={t('flow.identity.done')}>{t('flow.identity.doneBody')}</Alert>
				{:else}
					{#if form?.section === 'identity' && 'error' in form && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
					{#if data.profile.status === 'DuplicateReview' || data.profile.status === 'ContinuityReview'}<Alert title={t('profile.underReview.title')}>{t('profile.underReview.body')}</Alert>{/if}
					<form method="POST" action="?/identity" class="grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto]">
						<Label>{t('profile.identity.faceToken')}<Input name="faceToken" required placeholder={t('profile.identity.faceTokenPlaceholder')} /></Label>
						<Button type="submit">{t('profile.identity.verify')}</Button>
					</form>
					<p class="text-xs text-muted-foreground">{t('profile.identity.testTokens')}</p>
				{/if}
			</CardContent>
		</Card>
		<div class="flex flex-wrap justify-between gap-2">
			<Button href="/application?step=requirements" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('flow.back')}</Button>
			{#if data.done.identity}<Button href="/application?step=review">{t('flow.continue')}<ChevronRight class="size-4 rtl:rotate-180" /></Button>{/if}
		</div>
	{:else}
		<form method="POST" action="?/submit" class="grid gap-4">
			<Card>
				<CardHeader icon={Send}><CardTitle>{t('flow.review.title')}</CardTitle><CardDescription>{t('flow.review.lead')}</CardDescription></CardHeader>
				<CardContent class="grid gap-4 text-sm">
					<div class="grid gap-1 rounded-lg border p-3">
						<div class="font-medium"><bdi>{data.profile.personal?.givenNames} {data.profile.personal?.surname}</bdi></div>
						<div class="text-muted-foreground">{data.profile.personal?.dateOfBirth ? f.date(data.profile.personal.dateOfBirth) : ''} · {data.nationality ? country(data.nationality) : ''}</div>
					</div>
					{#each chosenItems as item (key(item))}
						<div class="grid gap-2 rounded-lg border p-3">
							<div class="flex flex-wrap items-center justify-between gap-2"><span class="font-medium">{country(item.destination)}</span><span class="text-muted-foreground">{item.name}</span></div>
							{#if item.publication.paymentRequired === false}
								<p class="text-muted-foreground">{t('apply.noPayment', { country: item.destination })}</p>
							{:else}
								{#each item.publication.fees as fee (fee.code)}
									<div class="flex justify-between gap-3" class:text-muted-foreground={fee.appliesWhen === 'expedited' && !expedite[key(item)]}><span>{feeLabel(fee, locale)}{fee.appliesWhen === 'expedited' ? ` ${t('apply.ifExpedited')}` : ''}</span><span>{f.number(fee.amount)}</span></div>
								{/each}
								<div class="flex justify-between border-t pt-2 font-medium"><span>{t('apply.total')}</span><span>{f.money(indicativeTotal(item, !!expedite[key(item)], data.nationality), item.publication.currency)}</span></div>
								{#if item.publication.expediteAvailable}<label class="flex items-center gap-2"><input type="checkbox" name={`${key(item)}:expedite`} bind:checked={expedite[key(item)]} />{t('apply.expedite')}</label>{/if}
							{/if}
						</div>
					{/each}
					{#if fa && fa.kind === 'home' && fa.publication?.questions.length}
						<div class="grid gap-4 sm:grid-cols-2">
							{#each fa.publication.questions as q (q.id)}
								<Label>{text(q.labels, locale, fa.publication.defaultLanguage) || q.label}<Input name={`home:${q.id}`} type={inputType(q.kind)} required={q.required} /></Label>
							{/each}
						</div>
					{/if}
					{#each data.withheld as w (`${w.country}:${w.requirement.code}`)}
						<Alert variant={w.requirement.required ? 'destructive' : 'default'}>{t(w.requirement.required ? 'flow.withheld.required' : 'flow.withheld.optional', { country: country(w.country), document: text(w.requirement.label, locale, w.defaultLanguage) })}</Alert>
					{/each}
					{#if chosenItems.some((i) => i.publication.financialEvidence === 'optional' || i.publication.financialEvidence === 'required')}
						<p class="text-muted-foreground">{t('flow.financialFiles', { countries: chosenItems.filter((i) => i.publication.financialEvidence === 'optional' || i.publication.financialEvidence === 'required').map((i) => country(i.destination)).join(', ') })}</p>
					{/if}
					{#if hostMissing}<Alert variant="destructive">{t('apply.first.hostMissing', { country: country(fa?.country ?? '') })}</Alert>{/if}
					{#if fa && fa.kind !== 'none'}<p class="text-muted-foreground">{fa.paymentMode === 'single' && data.chosen.length > 1 ? t('apply.first.payOnce', { country: country(fa.country ?? '') }) : t('apply.first.payEach')}</p>{/if}
					<p class="text-muted-foreground">{t('apply.first.card')}</p>
					<label class="flex items-start gap-2"><input type="checkbox" name="consent" required class="mt-0.5" /><span>{t('apply.consent')}</span></label>
				</CardContent>
			</Card>
			<div class="flex flex-wrap justify-between gap-2">
				<Button href="/application?step=identity" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('flow.back')}</Button>
				<Button type="submit" size="lg" disabled={hostMissing}>{t('flow.submit')}</Button>
			</div>
		</form>
	{/if}
	{#if data.step === 'details' && data.done.details}
		<div class="flex justify-end"><Button href="/application?step=countries">{t('flow.continue')}<ChevronRight class="size-4 rtl:rotate-180" /></Button></div>
	{/if}
</div>
