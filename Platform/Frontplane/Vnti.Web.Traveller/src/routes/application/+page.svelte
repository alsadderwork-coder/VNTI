<!--
	ADR-063 (walkthrough item 18): the one guided flow for a new application. Until it is submitted the traveller sees
	only this flow (plus language, sign out, help, member-country information and "Your data"); after submission the
	application page opens, where payment follows.
-->
<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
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
	import { selectClass } from '@vnti/ui/select.svelte';
	import ApplicantFormView, { formFor } from '@vnti/ui/applicant-form.svelte';
	import PersonalCard from '#lib/profile/PersonalCard.svelte';
	import PassportCard from '#lib/profile/PassportCard.svelte';
	import PassportPortrait from '#lib/profile/PassportPortrait.svelte';
	import IdentityProblem from '#lib/profile/IdentityProblem.svelte';
	import ProfileDocuments from '#lib/profile/ProfileDocuments.svelte';
	import { documentTypes, pagePortrait, underReview } from '#lib/profile/documents.js';
	import EmployerFields from '#lib/profile/EmployerFields.svelte';
	import ContactFields from '#lib/profile/ContactFields.svelte';
	import { text } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { CatalogueItem } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, country, locale } = $derived(i18n(data.locale));
	const stepKeys = ['details', 'countries', 'requirements', 'identity', 'review'] as const;
	const icons = { details: UserRound, countries: Globe2, requirements: ListChecks, identity: ScanFace, review: Send };
	/** A refusal keeps every field as typed; the page is not loaded again. */
	const keepTyped = () => ({ update }: { update: (o?: { reset?: boolean }) => Promise<void> }) => update({ reset: false });
	const key = (item: CatalogueItem) => `${item.destination}:${item.productCode}`;
	const chosenItems = $derived(data.offered.filter((i) => data.chosen.includes(i.destination)));
	// ADR-074: every member country is ticked by default; the traveller may untick any before submitting.
	let picked = $state<string[]>(
		untrack(() =>
			data.chosen.length
				? [...data.chosen]
				: data.offered.filter((i) => !(data.firstApproval?.needsInPersonCheck ?? []).includes(i.destination)).map((i) => i.destination)
		)
	);
	let uploads = $state(untrack(() => data.uploads));
	const asking = $derived([...data.homeAsking.map((i) => i.destination), ...data.chosen]);
	const docTypes = $derived(documentTypes([...data.homeAsking, ...data.offered], asking));
	// The list follows the uploads on this page: a document leaves it as soon as it is there (Ahmad 24 December 2026).
	const missingDocs = $derived(data.missingDocs.filter((m) => !uploads.some((u) => u.requirementCode === m.requirement.code)));
	const inputType = (kind: string) => (kind === 'number' ? 'number' : kind === 'date' ? 'date' : 'text');
	const fa = $derived(data.firstApproval);
	const portrait = $derived(pagePortrait(data.profile));
	const needsCheck = $derived(new Set(fa?.needsInPersonCheck ?? []));
	const hostMissing = $derived(fa?.kind === 'primary' && !data.chosen.includes(fa.country ?? ''));
	// The form of the current step and the action that keeps it: Back and the step links submit it, so nothing typed is lost.
	const keep: Partial<Record<(typeof stepKeys)[number], string>> = { details: '?/details', countries: '?/countries', requirements: '?/answers', review: '?/review' };
	const keepAction = $derived(keep[data.step]);
	const reachable = (i: number) => i <= stepKeys.findIndex((s) => !data.done[s]) || stepKeys.every((s, j) => j >= i || data.done[s]);
</script>

{#snippet typed()}
	<!-- Without a hosted provider (no SIMULATOR_PUBLIC_URL), the capture reference is typed. -->
	<form method="POST" action="?/identity" class="grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto]">
		<Label>{t('profile.identity.faceToken')}<Input name="faceToken" required placeholder={t('profile.identity.faceTokenPlaceholder')} /></Label>
		<Button type="submit">{t('profile.identity.verify')}</Button>
	</form>
	<p class="text-xs text-muted-foreground">{t('profile.identity.testTokens')}</p>
{/snippet}

<div class="grid gap-4">
	<PageHeader title={t('flow.title')} subtitle={t('flow.lead')} icon={ListChecks} />
	{#if data.replaces}<Alert>{t('applications.draft.replaces')}</Alert>{/if}

	<!-- The steps. A later one opens once the earlier ones are complete; going back is always possible. -->
	<ol class="grid gap-2 sm:grid-cols-5" aria-label={t('flow.steps')}>
		{#each stepKeys as s, i (s)}
			{@const Icon = icons[s]}
			{@const current = s === data.step}
			{@const look = `flex w-full items-center gap-2 rounded-xl border px-3 py-2 text-sm transition-colors ${current ? 'border-primary bg-primary/5 font-medium' : reachable(i) ? 'cursor-pointer hover:border-primary/40' : 'pointer-events-none opacity-50'}`}
			<li>
				{#snippet face()}
					<span class="flex size-7 shrink-0 items-center justify-center rounded-full {data.done[s] ? 'bg-success text-success-foreground' : current ? 'bg-primary text-primary-foreground' : 'bg-muted text-muted-foreground'}">
						{#if data.done[s]}<Check class="size-4" />{:else}<Icon class="size-4" />{/if}
					</span>
					<span class="min-w-0 text-start leading-snug"><span class="block text-xs text-muted-foreground">{t('flow.stepN', { n: i + 1 })}</span>{t(`flow.step.${s}`)}</span>
				{/snippet}
				{#if keepAction && !current && reachable(i)}
					<button type="submit" form="step" formaction={keepAction} formnovalidate name="go" value={s} class={look}>{@render face()}</button>
				{:else}
					<a href={reachable(i) ? `/application?step=${s}` : undefined} aria-current={current ? 'step' : undefined} class={look}>{@render face()}</a>
				{/if}
			</li>
		{/each}
	</ol>

	{#if form && 'error' in form && form.error && ['countries', 'answers', 'review'].includes(form.section ?? '')}<Alert variant="destructive" formError>{form.error}</Alert>{/if}

	{#if data.step === 'details'}
		<!-- Ahmad 22 December 2026: one Save for the step. -->
		<form id="step" method="POST" action="?/details" enctype="multipart/form-data" class="grid gap-4" use:enhance={keepTyped}>
			<PassportCard {data} {form} />
			<PersonalCard {data} {form} embedded />
			<div class="flex justify-end"><Button type="submit" size="lg">{t('profile.saveDetails')}<ChevronRight class="size-4 rtl:rotate-180" /></Button></div>
		</form>
	{:else if data.step === 'countries'}
		<form id="step" method="POST" action="?/countries" class="grid gap-4" use:enhance={keepTyped}>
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
								{#if needsCheck.has(item.destination)}<Badge variant="warning">{t('apply.inPerson.badge')}</Badge>{/if}
							</span>
						</label>
					{:else}
						<Alert>{t('apply.noProducts')}</Alert>
					{/each}
				</CardContent>
			</Card>
			<div class="flex flex-wrap justify-between gap-2">
				<Button type="submit" formaction="?/countries" formnovalidate name="go" value="details" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('flow.back')}</Button>
				<Button type="submit" disabled={picked.length === 0}>{t('flow.continue')}<ChevronRight class="size-4 rtl:rotate-180" /></Button>
			</div>
		</form>
	{:else if data.step === 'requirements'}
		<Card>
			<CardHeader>
				<CardTitle>{t('flow.docs.title')}</CardTitle>
				<CardDescription>{t('flow.docs.lead')}</CardDescription>
			</CardHeader>
			<CardContent>
				{#if docTypes.length}
					<ProfileDocuments types={docTypes} bind:uploads chosen={asking} locale={data.locale} {t} />
				{:else}
					<p class="text-sm text-muted-foreground">{t('flow.docs.none')}</p>
				{/if}
			</CardContent>
		</Card>

		<!-- The questions and the form each chosen country asks; kept until the application is submitted. -->
		<form id="step" method="POST" action="?/answers" class="grid gap-4" use:enhance={keepTyped}>
			{#if data.asks.employer}
				<Card>
					<CardHeader><CardTitle>{t('profile.employer.title')}</CardTitle><CardDescription>{fa?.kind === 'home' ? t('flow.employer.home', { country: country(fa.country ?? '') }) : t('flow.employer.lead')}</CardDescription></CardHeader>
					<CardContent>
						{#if form?.section === 'employer' && 'error' in form && form.error}<Alert variant="destructive" formError class="mb-3">{form.error}</Alert>{/if}
						<EmployerFields employer={data.employer} locale={data.locale} required={data.asks.employerRequired} />
					</CardContent>
				</Card>
			{/if}
			{#if data.asks.contact}
				<Card>
					<CardHeader><CardTitle>{t('profile.contact.title')}</CardTitle><CardDescription>{fa?.kind === 'home' ? t('flow.contact.home', { country: country(fa.country ?? '') }) : t('flow.contact.lead')}</CardDescription></CardHeader>
					<CardContent class="grid gap-4 sm:grid-cols-2">
						{#if form?.section === 'contact' && 'error' in form && form.error}<Alert variant="destructive" formError class="sm:col-span-2">{form.error}</Alert>{/if}
						<ContactFields contact={data.contact} had={!!data.profile.contact} locale={data.locale} nationality={data.nationality} homeNationality={data.homeNationality} required={data.asks.contactRequired} />
					</CardContent>
				</Card>
			{/if}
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
			{#if missingDocs.length}
				<Alert variant="destructive" title={t('apply.docs.missing')}>
					{#each missingDocs as m (m.requirement.code)}<div>{text(m.requirement.label, locale, m.defaultLanguage) || m.requirement.code}</div>{/each}
				</Alert>
			{/if}
			<div class="flex flex-wrap justify-between gap-2">
				<Button type="submit" formaction="?/answers" formnovalidate name="go" value="countries" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('flow.back')}</Button>
				<Button type="submit">{t('flow.continue')}<ChevronRight class="size-4 rtl:rotate-180" /></Button>
			</div>
		</form>
	{:else if data.step === 'identity'}
		<Card>
			<CardHeader icon={ScanFace}><CardTitle>{t('flow.identity.title')}</CardTitle><CardDescription>{t('profile.identity.lead')}</CardDescription></CardHeader>
			<CardContent class="grid gap-4">
				{#if form?.section === 'identity' && 'error' in form && form.error}<IdentityProblem text={form.error} registerUrl={data.registerUrl} {t} />{/if}
				{#if data.identityError}<IdentityProblem text={data.identityError} registerUrl={data.registerUrl} {t} />{/if}
				{#if data.done.identity}
					<Alert title={t('flow.identity.done')}>{t('flow.identity.doneBody')}</Alert>
					<!-- ADR-086: not asked twice in one application, but the traveller may repeat it. -->
					{#if data.identityCapture}
						<div><Button href={data.identityCapture} variant="outline" size="sm">{t('profile.identity.again')}</Button></div>
					{:else}
						<details class="rounded-lg border p-3">
							<summary class="cursor-pointer text-sm font-medium">{t('profile.identity.again')}</summary>
							<div class="mt-3">{@render typed()}</div>
						</details>
					{/if}
				{:else}
					{#if underReview(data.profile)}<Alert title={t('profile.underReview.title')}>{t(data.profile.status === 'DocumentReview' ? 'profile.underReview.document' : 'profile.underReview.body')}</Alert>{/if}
					{#if underReview(data.profile)}
						<!-- Nothing to do until the officer has decided. -->
					{:else if data.identityCapture}
						{#if portrait}<PassportPortrait src={portrait} {t} />{/if}
						<p class="text-sm text-muted-foreground">{t('profile.identity.hosted')}</p>
					{:else}
						{@render typed()}
					{/if}
				{/if}
			</CardContent>
		</Card>
		<div class="flex flex-wrap justify-between gap-2">
			<Button href="/application?step=requirements" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('flow.back')}</Button>
			{#if data.done.identity}<Button href="/application?step=review">{t('flow.continue')}<ChevronRight class="size-4 rtl:rotate-180" /></Button>{:else if data.identityCapture && !underReview(data.profile)}<Button href={data.identityCapture}>{t('profile.identity.verify')}<ChevronRight class="size-4 rtl:rotate-180" /></Button>{/if}
		</div>
	{:else}
		<form id="step" method="POST" action="?/submit" class="grid gap-4">
			<Card>
				<CardHeader icon={Send}><CardTitle>{t('flow.review.title')}</CardTitle><CardDescription>{t('flow.review.lead')}</CardDescription></CardHeader>
				<CardContent class="grid gap-4 text-sm">
					<div class="grid gap-1 rounded-lg border p-3">
						<div class="font-medium"><bdi>{data.profile.personal?.fullName}</bdi></div>
						<div class="text-muted-foreground">{data.profile.personal?.dateOfBirth ? f.date(data.profile.personal.dateOfBirth) : ''} · {data.nationality ? country(data.nationality) : ''}</div>
					</div>
					{#each chosenItems as item (key(item))}
						<div class="grid gap-2 rounded-lg border p-3">
							<div class="flex flex-wrap items-center justify-between gap-2"><span class="font-medium">{country(item.destination)}</span><span class="text-muted-foreground">{item.name}</span></div>
						</div>
					{/each}
					{#if fa && fa.kind === 'home' && fa.publication?.questions.length}
						<div class="grid gap-4 sm:grid-cols-2">
							{#each fa.publication.questions as q (q.id)}
								<Label>{text(q.labels, locale, fa.publication.defaultLanguage) || q.label}{q.required ? '' : ` ${t('apply.optional')}`}
									{#if q.kind === 'choice'}
										<select name={`home:${q.id}`} required={q.required} class={selectClass} value={data.answers.home?.[q.id] ?? ''}>
											<option value="">{t('apply.choose')}</option>
											{#each fa.publication.lookups?.[q.lookup ?? ''] ?? [] as o (o.code)}<option value={o.code}>{text(o.label, locale, fa.publication.defaultLanguage)}</option>{/each}
										</select>
									{:else}
										<Input name={`home:${q.id}`} type={inputType(q.kind)} required={q.required} value={data.answers.home?.[q.id] ?? ''} />
									{/if}
								</Label>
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
					{#if fa && fa.kind !== 'none'}<p class="text-muted-foreground">{t('apply.first.payEach', { country: country(fa.country ?? '') })}</p>{/if}
					{#if fa?.publication?.fees.length || chosenItems.some((i) => i.publication.fees.length)}<p class="font-medium">{t('apply.noRefund')}</p>{/if}
					<p class="text-muted-foreground">{t('apply.first.card')}</p>
					<label class="flex items-start gap-2"><input type="checkbox" name="consent" required class="mt-0.5" /><span>{t('apply.consent')}</span></label>
				</CardContent>
			</Card>
			<div class="flex flex-wrap justify-between gap-2">
				<Button type="submit" formaction="?/review" formnovalidate name="go" value="identity" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('flow.back')}</Button>
				<Button type="submit" size="lg" disabled={hostMissing}>{t(fa?.publication?.fees.length ? 'flow.submitPay' : 'flow.submit')}</Button>
			</div>
		</form>
	{/if}
</div>
