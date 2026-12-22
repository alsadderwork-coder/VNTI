<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { selectClass } from '@vnti/ui/select.svelte';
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
	import { Paperclip, SquarePen, FileText, BadgeCheck } from '@lucide/svelte';
	import ApplicantFormView, { formFor } from '@vnti/ui/applicant-form.svelte';
	import type { CatalogueItem } from '#lib/types.js';
	import { feeLabel, indicativeTotal, text } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	let chosen = $state<string[]>([]);
	let expedite = $state<Record<string, boolean>>({});
	const { t, f, n, country, locale } = $derived(i18n(data.locale));

	const key = (item: CatalogueItem) => `${item.destination}:${item.productCode}`;
	const total = (item: CatalogueItem) => indicativeTotal(item, !!expedite[key(item)], data.nationality);
	const exempt = (fee: CatalogueItem['publication']['fees'][number]) => !!data.nationality && !!fee.exemptNationalities?.includes(data.nationality);

	// ADR-063 (walkthrough item 17): documents come only from the profile. A type a chosen country requires and the
	// profile lacks blocks the submission, with a link to the profile.
	const chosenItems = $derived(data.catalogue.filter((i) => chosen.includes(key(i))));
	const profileHas = (code: string) => data.uploads.some((u) => u.destination === '*' && u.requirementCode === code);
	const missing = (item: CatalogueItem) => (item.publication.attachments ?? []).filter((r) => r.required && !profileHas(r.code));
	const blocked = $derived(chosenItems.filter((i) => missing(i).length > 0));

	// ADR-049 decision 1, ADR-051 decision 1: who decides first. For a citizen of a country that is not a member, the
	// member country that holds the profile; it must be part of the application.
	const fa = $derived(data.firstApproval);
	const hostMissing = $derived(!data.amend && fa?.kind === 'primary' && chosen.length > 0 && !chosenItems.some((i) => i.destination === fa.country));
	const approver = $derived(fa?.country ?? null);
	const approverPays = $derived(fa?.paymentMode ?? null);

	// ADR-061 decision 7: countries that need an in-person check at a member border first cannot be chosen yet.
	const needsCheck = $derived(new Set(fa?.needsInPersonCheck ?? []));
	const allKeys = $derived(data.catalogue.filter((i) => !needsCheck.has(i.destination)).map(key));
	// ADR-074 (Ahmad 22 Dec 08:24Z): every member that accepts the traveller is ticked by default; the traveller may
	// untick countries before paying. An unticked country can be added later as an amendment, with no new home fee.
	let defaulted = false;
	$effect(() => {
		if (!defaulted && !data.amend && allKeys.length) {
			defaulted = true;
			chosen = [...allKeys];
		}
	});
	const deadlock = $derived(!data.amend && data.catalogue.length > 0 && data.catalogue.every((i) => needsCheck.has(i.destination)));
	const firstApprovalLabel = (mode: string | null | undefined) => (mode === 'required' ? t('apply.firstApprovalRequired') : null);
	const accepted = (item: CatalogueItem) => (item.publication.travelDocuments?.length ? item.publication.travelDocuments : ['P']);
	const documentChoices = (item: CatalogueItem) => accepted(item).filter((d) => data.heldDocuments.includes(d));
	const inputType = (kind: string) => (kind === 'number' ? 'number' : kind === 'date' ? 'date' : 'text');
</script>

<div class="grid gap-6">
	<PageHeader title={data.amend ? t('apply.amend.title') : t('apply.title')} subtitle={data.amend ? t('apply.amend.lead') : t('apply.lead')} icon={SquarePen} />
	{#if data.amend}
		<Alert title={t('apply.amend.note', { country: country(data.amend.firstApprover) })}>
			{data.amend.included.length ? t('apply.amend.included', { countries: data.amend.included.map((c) => country(c)).join(', ') }) : ''}
		</Alert>
	{/if}

	{#if data.profileStatus !== 'Active'}
		<Alert variant="destructive" title={t('apply.notReady.title')}>{t('apply.notReady.before')} <a class="underline" href="/profile">{t('apply.notReady.link')}</a> {t('apply.notReady.after')}</Alert>
	{/if}
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if deadlock}
		<Alert variant="destructive" title={t('apply.inPerson.deadlockTitle')}>{t('apply.inPerson.deadlock')}</Alert>
	{:else if needsCheck.size}
		<Alert title={t('apply.inPerson.title')}>{t('apply.inPerson.some', { countries: [...needsCheck].map((c) => country(c)).join(', ') })}</Alert>
	{/if}
	{#if data.lanesOnly.length}
		<Alert title={t('apply.lanesOnly.title')}>
			{#each data.lanesOnly as c (c.country)}<div><span class="font-medium">{c.country}</span>{c.fastTrackLanes ? `: ${c.fastTrackLanes}` : ''}</div>{/each}
		</Alert>
	{/if}

	{#if data.catalogue.length > 1}
		<!-- ADR-028: choosing several destinations is one click, but nothing is ever sent without the traveller's choice. -->
		<div class="flex flex-wrap items-center gap-2 text-sm">
			<Button type="button" variant="outline" size="sm" onclick={() => (chosen = [...allKeys])} disabled={chosen.length === allKeys.length}>{t('apply.selectAll')}</Button>
			<Button type="button" variant="ghost" size="sm" onclick={() => (chosen = [])} disabled={chosen.length === 0}>{t('apply.clearAll')}</Button>
			<span class="text-muted-foreground">{t('apply.selectAllNote')}</span>
		</div>
	{/if}

	<form method="POST" class="grid gap-6">
		{#each data.catalogue as item (key(item))}
			<Card class={chosen.includes(key(item)) ? 'border-primary ring-4 ring-primary/12 transition-shadow' : 'transition-shadow hover:border-primary/40'}>
				<CardHeader>
					<label class="flex min-w-0 cursor-pointer items-start gap-3">
						<input type="checkbox" name="product" value={key(item)} bind:group={chosen} class="mt-3.5" disabled={needsCheck.has(item.destination)} aria-label={`${country(item.destination)}: ${item.name}`} />
						<span aria-hidden="true" class="flex size-11 shrink-0 items-center justify-center rounded-2xl bg-gradient-to-br from-[#0b1d4a] to-[#1d4ed8] font-mono text-xs font-semibold tracking-wider text-white">{item.destination}</span>
						<div class="grid min-w-0 gap-1">
							<CardTitle>{country(item.destination)}</CardTitle>
							<CardDescription><span class="font-medium text-foreground">{item.name}.</span> {text(item.publication.content?.summary, locale, item.publication.defaultLanguage) || item.publication.description} <a class="font-medium text-primary underline-offset-4 hover:underline" href={`/services/${item.destination}/${item.productCode}`}>{t('apply.details')}</a></CardDescription>
							<div class="flex flex-wrap gap-2 pt-1">
								<Badge variant="outline">{t('apply.validDays', { days: item.publication.validityDays })}</Badge>
								<Badge variant="outline">{t('apply.stayDays', { days: item.publication.maxStayDays })}</Badge>
								<Badge variant="outline">{item.publication.maxEntries ? n('svc.entries.count', item.publication.maxEntries) : t('svc.entries.multiple')}</Badge>
								{#if item.publication.attachments?.length}<Badge variant="secondary"><Paperclip class="size-3" />{n('svc.documentsCount', item.publication.attachments.length)}</Badge>{/if}
								<Badge variant="outline">{t('apply.version', { version: item.version })}</Badge>
								{#if needsCheck.has(item.destination)}<Badge variant="warning">{t('apply.inPerson.badge')}</Badge>{/if}
								{#if item.publication.benefits?.fastTrackLanes}<Badge variant="success">{t('apply.fastTrack')}</Badge>{/if}
								{#if item.publication.kind === 'laneEnrolment'}<Badge variant="outline">{t('apply.laneEnrolment')}</Badge>{/if}
								{#if item.publication.nationalAuthorisation === 'linked'}<Badge variant="outline">{t('apply.nationallyLinked')}</Badge>{/if}
								{#if accepted(item).includes('ID')}<Badge variant="outline">{t('apply.idCardAccepted')}</Badge>{/if}
								{#if firstApprovalLabel(item.publication.firstApproval)}<Badge variant="outline">{firstApprovalLabel(item.publication.firstApproval)}</Badge>{/if}
								{#if item.publication.identity?.employer}<Badge variant="outline">{item.publication.identity.employerRequired ? t('apply.employerRequired') : t('apply.employerShared')}</Badge>{/if}
							</div>
						</div>
					</label>
				</CardHeader>
				{#if chosen.includes(key(item))}
					<CardContent class="grid gap-4">
						{#if documentChoices(item).length > 1}
							<Label>{t('apply.travelDocument')}
								<select name={`${key(item)}:travelDocument`} class={selectClass}>
									{#each documentChoices(item) as d (d)}<option value={d}>{d === 'ID' ? t('apply.travelDocument.id') : t('apply.travelDocument.passport')}</option>{/each}
								</select>
							</Label>
						{:else if documentChoices(item).length === 1}
							<input type="hidden" name={`${key(item)}:travelDocument`} value={documentChoices(item)[0]} />
						{/if}
						<div class="grid gap-4 sm:grid-cols-2">
							{#each item.publication.questions as q (q.id)}
								{@const lang = item.publication.defaultLanguage}
								<Label>{text(q.labels, locale, lang) || q.label}{q.required ? '' : ` ${t('apply.optional')}`}
									{#if q.kind === 'choice'}
										<!-- ADR-042: the answer is the option's code; the label is shown in the traveller's language. -->
										<select name={`${key(item)}:${q.id}`} required={q.required} class={selectClass}>
											<option value="">{t('apply.choose')}</option>
											{#each item.publication.lookups?.[q.lookup ?? ''] ?? [] as o (o.code)}<option value={o.code}>{text(o.label, locale, lang)}</option>{/each}
										</select>
									{:else}
										<Input name={`${key(item)}:${q.id}`} type={inputType(q.kind)} required={q.required} step={q.kind === 'number' ? 'any' : undefined} />
									{/if}
									{#if text(q.hint, locale, lang)}<span class="text-xs font-normal text-muted-foreground">{text(q.hint, locale, lang)}</span>{/if}
								</Label>
							{/each}
						</div>
						{@const applicantForm = formFor(item.publication.forms, data.nationality)}
						{#if applicantForm?.layout}
							<!-- ADR-059: the form this country set for the traveller's nationality. -->
							<div class="grid gap-4 rounded-xl border border-primary/25 bg-primary/[0.03] p-4 sm:p-5">
								<div class="flex items-center gap-2 font-medium"><FileText class="size-4 text-primary" />{text(applicantForm.name, locale, item.publication.defaultLanguage) || t('apply.form')}</div>
								<ApplicantFormView layout={applicantForm.layout} language={locale} defaultLanguage={item.publication.defaultLanguage ?? 'en'} lookups={item.publication.lookups} namePrefix={`${key(item)}:`} chooseLabel={t('apply.choose')} />
							</div>
						{/if}
						{#if item.publication.paymentRequired === false}
							<!-- ADR-059: this country takes no payment; the request goes to it as soon as it is submitted. -->
							<div class="flex items-start gap-2 rounded-lg border border-success/30 bg-success/5 p-3 text-sm sm:p-4"><BadgeCheck class="mt-0.5 size-4 shrink-0 text-success" />{t('apply.noPayment', { country: item.destination })}</div>
						{:else}
						<div class="rounded-lg border bg-muted/50 p-3 text-sm sm:p-4">
							<div class="mb-2 font-medium">{t('apply.fees', { currency: item.publication.currency })}</div>
							{#each item.publication.fees as fee (fee.code)}
								<div class="flex justify-between gap-3" class:text-muted-foreground={(fee.appliesWhen === 'expedited' && !expedite[key(item)]) || exempt(fee)}>
									<span>{feeLabel(fee, locale)}{fee.appliesWhen === 'expedited' ? ` ${t('apply.ifExpedited')}` : ''}{exempt(fee) ? ` ${t('apply.exempt')}` : ''}</span><span class:line-through={exempt(fee)}>{f.number(fee.amount)}</span>
								</div>
							{/each}
							{#if item.publication.platformFee}
								{@const pf = item.publication.platformFee}
								<div class="flex justify-between gap-3 text-muted-foreground"><span class="min-w-0">{pf.label}</span><span>{f.number(expedite[key(item)] && pf.expeditedAmount !== null ? pf.expeditedAmount : pf.amount)}</span></div>
							{/if}
							<div class="mt-2 flex justify-between border-t pt-2 font-medium"><span>{t('apply.total')}</span><span>{f.money(total(item), item.publication.currency)}</span></div>
							<p class="mt-2 text-xs text-muted-foreground">{t('apply.quoteNote')}</p>
						</div>
						{/if}
						{#if item.publication.expediteAvailable}
							<label class="flex items-center gap-2 text-sm">
								<input type="checkbox" name={`${key(item)}:expedite`} bind:checked={expedite[key(item)]} /> {t('apply.expedite')}
							</label>
						{/if}
						<label class="flex items-center gap-2 text-sm">
							<input type="checkbox" name={`${key(item)}:priority`} /> {t('apply.priority')}
						</label>
						{#if item.publication.targets?.standardHours || item.publication.targets?.expeditedHours}
							{@const target = expedite[key(item)] ? item.publication.targets?.expeditedHours : item.publication.targets?.standardHours}
							{#if target}<p class="text-xs text-muted-foreground">{t('apply.target', { hours: target })}</p>{/if}
						{/if}
					</CardContent>
				{/if}
			</Card>
		{:else}
			<Alert>{t('apply.noProducts')}</Alert>
		{/each}


		{#if chosen.length && fa && fa.kind !== 'none' && !data.amend}
			<Card>
				<CardHeader>
					<CardTitle>{t('apply.first.title')}</CardTitle>
					<CardDescription>{fa.kind === 'home' ? t('apply.first.home', { country: country(fa.country ?? '') }) : t('apply.first.host', { country: country(fa.country ?? '') })}</CardDescription>
				</CardHeader>
				<CardContent class="grid gap-4 text-sm">
					{#if fa.kind === 'home' && fa.publication?.questions.length}
						<div class="grid gap-4 sm:grid-cols-2">
							{#each fa.publication.questions as q (q.id)}
								{@const lang = fa.publication.defaultLanguage}
								<Label>{text(q.labels, locale, lang) || q.label}{q.required ? '' : ` ${t('apply.optional')}`}
									{#if q.kind === 'choice'}
										<select name={`home:${q.id}`} required={q.required} class={selectClass}>
											<option value="">{t('apply.choose')}</option>
											{#each fa.publication.lookups?.[q.lookup ?? ''] ?? [] as o (o.code)}<option value={o.code}>{text(o.label, locale, lang)}</option>{/each}
										</select>
									{:else}
										<Input name={`home:${q.id}`} type={inputType(q.kind)} required={q.required} />
									{/if}
								</Label>
							{/each}
						</div>
					{:else if hostMissing}
						<Alert variant="destructive">{t('apply.first.hostMissing', { country: country(fa.country ?? '') })}</Alert>
					{/if}
					{#if chosen.length > 1}<p class="text-muted-foreground">{t('apply.first.waiting')}</p>{/if}
					{#if approver && chosen.length > 1}
						<p class="text-muted-foreground">{approverPays === 'single' ? t('apply.first.payOnce', { country: country(approver) }) : t('apply.first.payEach')}</p>
					{/if}
					<p class="text-muted-foreground">{t('apply.first.card')}</p>
				</CardContent>
			</Card>
		{/if}

		{#if data.catalogue.length}
			<Card>
				<CardContent class="grid gap-4">
					{#if data.amend}<input type="hidden" name="amend" value={data.amend.id} />{/if}
					<label class="flex items-start gap-2 text-sm">
						<input type="checkbox" name="consent" required class="mt-0.5" />
						<span>{t('apply.consent')}</span>
					</label>
					{#if blocked.length}
						<Alert variant="destructive" title={t('apply.docs.missing')}>
							{#each blocked as i (key(i))}<div>{country(i.destination)}: {missing(i).map((r) => text(r.label, locale, i.publication.defaultLanguage) || r.code).join(', ')}</div>{/each}
							<a class="font-medium underline" href="/profile#documents">{t('apply.docs.toProfile')}</a>
						</Alert>
					{/if}
					<div><Button type="submit" size="lg" class="max-sm:w-full" disabled={chosen.length === 0 || data.profileStatus !== 'Active' || blocked.length > 0 || hostMissing}>{chosen.length === 0 ? t('apply.submitNone') : chosen.length === 1 ? t('apply.submitOne') : t('apply.submitMany', { count: chosen.length })}</Button></div>
				</CardContent>
			</Card>
		{/if}
	</form>
</div>
