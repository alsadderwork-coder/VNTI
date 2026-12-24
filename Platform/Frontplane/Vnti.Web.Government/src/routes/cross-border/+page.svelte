<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import { Globe, Send } from '@lucide/svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import DateRange from '#lib/DateRange.svelte';
	import Pager from '#lib/Pager.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status, scope, country } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const scopes = (values: string[]) => values.map(scope).join(t('common.listSeparator'));
	const statuses = ['Pending', 'ClarificationRequested', 'Released', 'Refused', 'NoRecord', 'Withdrawn', 'Undeliverable', 'InvalidResponse'];
	const variant = (s: string) => (s === 'Pending' || s === 'ClarificationRequested' ? 'warning' : s === 'Released' ? 'success' : 'outline') as never;
	const values = $derived((form as { values?: Record<string, unknown> } | null)?.values);
</script>

<div class="grid gap-4">
	<PageHeader title={t('xb.title')} subtitle={t('xb.description')} icon={Globe} />

	{#if data.tabs.incoming && data.tabs.outgoing}
		<nav class="inline-flex w-fit items-center gap-1 rounded-lg border bg-card p-1 text-sm" aria-label={t('xb.title')}>
			{#each [['incoming', t('xb.tab.incoming')], ['outgoing', t('xb.tab.outgoing')]] as [value, label] (value)}
				<a href={`/cross-border?tab=${value}`} class="rounded-md px-3 py-1.5 font-medium {data.tab === value ? 'bg-primary/10 text-primary' : 'text-muted-foreground hover:text-foreground'}" aria-current={data.tab === value ? 'page' : undefined}>{label}</a>
			{/each}
		</nav>
	{/if}
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	{#if data.tab === 'outgoing' && data.options}
		<Card>
			<CardHeader icon={Send}><CardTitle>{t('xb.new')}</CardTitle><CardDescription>{t('xb.new.help')}</CardDescription></CardHeader>
			<CardContent>
				<form method="POST" action="?/request" class="grid gap-4">
					<div class="grid gap-4 sm:grid-cols-3">
						<Label>{t('xb.applicationNumber')}<Input name="applicationNumber" required maxlength={100} value={String(values?.applicationNumber ?? data.application ?? '')} class="font-mono" /></Label>
						<Label>{t('xb.provider')}<Select name="providerCountry" required value={String(values?.providerCountry ?? '')}>
							<option value="" disabled>{t('xb.providerPick')}</option>
							{#each data.options.members as m (m)}<option value={m}>{country(m)} ({m})</option>{/each}
						</Select></Label>
						<Label>{t('case.ask.legalBasis')}<Select name="legalBasisCode" required value={String(values?.legalBasisCode ?? '')}>
							<option value="" disabled>{t('xb.basisPick')}</option>
							{#each data.options.legalBases as b (b.code)}<option value={b.code}>{pick(b.label, page.data.locale)}</option>{/each}
						</Select></Label>
					</div>
					<Label>{t('case.ask.purpose')}<Input name="purpose" required maxlength={500} placeholder={t('case.ask.purposeHint')} value={String(values?.purpose ?? '')} /></Label>
					<fieldset class="flex flex-wrap gap-x-5 gap-y-3">
						<legend class="mb-2 text-sm font-medium">{t('case.ask.data')}</legend>
						{#each data.options.scopes as sc (sc)}
							<label class="flex items-center gap-2 text-sm"><input type="checkbox" name="scope" value={sc} /> {scope(sc)}</label>
						{/each}
					</fieldset>
					<Label>{t('xb.extraRequested')}<Textarea name="extraRequested" maxlength={2000} rows={2} /><span class="font-normal text-muted-foreground">{t('xb.extraHelp')}</span></Label>
					<p class="text-xs text-muted-foreground">{t('xb.matchNote')}</p>
					<div><Button type="submit" class="max-sm:w-full">{t('case.rfi.send')}</Button></div>
				</form>
			</CardContent>
		</Card>
	{/if}

	<FilterCard submitLabel={t('ui.search')} resetLabel={t('ui.reset')} resetHref={`/cross-border?tab=${data.tab}`}>
		<input type="hidden" name="tab" value={data.tab} />
		<DateRange range={data.range} />
		<Label>{t('apps.status')}<Select name="status" value={data.status}>
			<option value="">{t('apps.all')}</option>
			{#each statuses as s (s)}<option value={s}>{status(s)}</option>{/each}
		</Select></Label>
		{#if data.tab === 'outgoing'}<Label>{t('xb.applicationNumber')}<Input name="application" value={data.application} class="font-mono" /></Label>{/if}
	</FilterCard>

	{#each data.requests as r (r.id)}
		<Card>
			<CardHeader>
				<CardTitle>{r.direction === 'Incoming' ? t('xb.from', { country: r.counterpartCountry, number: r.applicationNumber }) : t('xb.to', { country: r.counterpartCountry, number: r.applicationNumber })}</CardTitle>
				<CardDescription>
					{t(r.direction === 'Incoming' ? 'xb.received' : 'xb.sent', { when: when(r.requestedAt) })}
					{#if r.dueAt}{t('xb.due', { when: fmt.date(r.dueAt) })}{/if}
				</CardDescription>
				{#snippet actions()}
					<div class="flex flex-wrap gap-1">
						{#if r.overdue}<Badge variant="destructive">{t('xb.overdue')}</Badge>{/if}
						<Badge variant={variant(r.status)}>{status(r.status)}</Badge>
					</div>
				{/snippet}
			</CardHeader>
			<CardContent class="grid gap-4 text-sm">
				<dl class="details-grid">
					<dt class="text-muted-foreground">{t('case.ask.purpose')}</dt><dd><bdi>{r.purpose}</bdi></dd>
					<dt class="text-muted-foreground">{t('case.ask.legalBasis')}</dt><dd><bdi>{r.legalBasis}</bdi></dd>
					<dt class="text-muted-foreground">{t('xb.askedFor')}</dt><dd>{scopes(r.scope)}</dd>
					{#if r.extraRequested}<dt class="text-muted-foreground">{t('xb.extraRequested')}</dt><dd dir="auto">{r.extraRequested}</dd>{/if}
				</dl>
				{#if r.clarifications?.length}
					<ol class="grid gap-2 border-t pt-3">
						{#each r.clarifications as c, i (i)}
							<li class="rounded-lg bg-muted/60 p-2.5">
								<div class="text-xs font-medium text-muted-foreground">{c.from === 'provider' ? t('xb.clar.question', { country: r.direction === 'Incoming' ? t('xb.clar.us') : r.counterpartCountry }) : t('xb.clar.answer', { country: r.direction === 'Outgoing' ? t('xb.clar.us') : r.counterpartCountry })} · {when(c.at)}</div>
								<p dir="auto">{c.text}</p>
							</li>
						{/each}
					</ol>
				{/if}
				{#if r.direction === 'Outgoing' && r.status === 'ClarificationRequested'}
					<form method="POST" action="?/clarify" class="grid gap-3 border-t pt-4">
						<input type="hidden" name="id" value={r.id} />
						<Label>{t('xb.clar.yourAnswer')} <Textarea name="text" required minlength={3} maxlength={2000} rows={3} /></Label>
						<div><Button type="submit" class="max-sm:w-full">{t('xb.clar.send')}</Button></div>
					</form>
				{/if}
				{#if r.direction === 'Outgoing' && (r.status === 'Pending' || r.status === 'ClarificationRequested')}
					<details class="border-t pt-3">
						<summary class="cursor-pointer font-medium">{t('xb.withdraw')}</summary>
						<form method="POST" action="?/withdraw" class="mt-3 grid gap-3">
							<input type="hidden" name="id" value={r.id} />
							<Label>{t('common.reason')} <span class="text-destructive">*</span><Input name="text" required minlength={3} maxlength={2000} /></Label>
							<div><Button type="submit" variant="destructive" class="max-sm:w-full">{t('xb.withdraw')}</Button></div>
						</form>
					</details>
				{/if}
				{#if r.direction === 'Incoming' && r.status === 'ClarificationRequested'}
					<p class="border-t pt-3 text-muted-foreground">{t('xb.clar.waiting', { country: r.counterpartCountry })}</p>
				{:else if r.direction === 'Incoming' && r.status === 'Pending'}
					<details class="border-t pt-3">
						<summary class="cursor-pointer font-medium">{t('xb.clar.ask')}</summary>
						<form method="POST" action="?/clarification" class="mt-3 grid gap-3">
							<input type="hidden" name="id" value={r.id} />
							<Label>{t('xb.clar.yourQuestion')} <span class="text-destructive">*</span><Textarea name="text" required minlength={3} maxlength={2000} rows={3} /></Label>
							<span class="text-xs text-muted-foreground">{t('xb.clar.help')}</span>
							<div><Button type="submit" variant="outline" class="max-sm:w-full">{t('xb.clar.ask')}</Button></div>
						</form>
					</details>
					<form method="POST" action="?/decide" class="grid gap-4 border-t pt-4">
						<input type="hidden" name="id" value={r.id} />
						<fieldset class="grid gap-2">
							<legend class="mb-2 font-medium">{t('xb.scopes')}</legend>
							{#each r.scope as sc (sc)}
								<label class="flex items-center gap-2"><input type="checkbox" name="scope" value={sc} /> {scope(sc)} ({r.availableRecords?.[sc] ?? 0})</label>
							{/each}
						</fieldset>
						<div class="grid gap-4 sm:grid-cols-[14rem_minmax(0,1fr)]">
							<Label>{t('xb.decision')}
								<Select name="decision">
									<option value="release">{t('xb.release')}</option>
									<option value="refuse">{t('xb.refuse')}</option>
								</Select>
							</Label>
							<Label>{t('xb.note')}<Input name="note" required maxlength={500} /></Label>
						</div>
						<Label>{t('xb.extraShared')}<Textarea name="extraShared" maxlength={2000} rows={2} /><span class="font-normal text-muted-foreground">{t('xb.extraHelp')}</span></Label>
						<div><Button type="submit" class="max-sm:w-full">{t('xb.record')}</Button></div>
					</form>
				{:else if r.status !== 'Pending' && r.status !== 'ClarificationRequested'}
					<div class="grid gap-1 border-t pt-3">
						<p class="text-muted-foreground">{status(r.status)} {when(r.decidedAt)}{r.releasedScope.length ? `: ${scopes(r.releasedScope)}` : ''}. <span dir="auto">{r.decisionNote ?? ''}</span></p>
						{#if r.extraShared}<p><span class="font-medium">{t('xb.extraShared')}:</span> <span dir="auto">{r.extraShared}</span></p>{/if}
						{#if r.direction === 'Outgoing' && r.status === 'Released' && r.data}
							<p class="text-xs text-muted-foreground">{t('case.ask.released', { scopes: scopes(r.releasedScope), country: r.counterpartCountry })}</p>
							{#if r.data.applications}
								<div class="font-medium">{t('nav.applications')}</div>
								{#each r.data.applications as a (a.applicationNumber)}
									<div class="font-mono text-xs">{a.applicationNumber} {a.productCode}: {status(a.status)}, {t('case.received', { when: when(a.receivedAt) })}{a.decidedAt ? `, ${t('case.decided', { when: when(a.decidedAt) })}` : ''}</div>
								{:else}<div class="text-xs text-muted-foreground">{t('case.ask.noneHeld')}</div>{/each}
							{/if}
							{#if r.data.decisions}
								<div class="font-medium">{t('case.ask.decisions')}</div>
								{#each r.data.decisions as dc (dc.applicationNumber + dc.decidedAt)}
									<div class="font-mono text-xs">{dc.applicationNumber}: {status(dc.outcome)} ({dc.reasonCode}, {status(dc.stage)}) {when(dc.decidedAt)}</div>
								{:else}<div class="text-xs text-muted-foreground">{t('case.ask.noneHeld')}</div>{/each}
							{/if}
							{#if r.data.authorisations}
								<div class="font-medium">{t('nav.authorisations')}</div>
								{#each r.data.authorisations as au (au.authorisationNumber)}
									<div class="font-mono text-xs">{au.authorisationNumber} {au.productCode}: {status(au.status)}, {t('common.range', { from: when(au.validFrom), to: when(au.validUntil) })}</div>
								{:else}<div class="text-xs text-muted-foreground">{t('case.ask.noneHeld')}</div>{/each}
							{/if}
						{/if}
					</div>
				{/if}
			</CardContent>
		</Card>
	{:else}
		<EmptyState icon={Globe} title={t('xb.none')} />
	{/each}
	<Pager page={data.paging.page} size={data.paging.size} total={data.paging.total} />
</div>
