<script lang="ts">
	import { FileText, Hand, House } from '@lucide/svelte';
	import FilterLinks from '@vnti/ui/filter-links.svelte';
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { statusVariant } from '#lib/index.js';
	import { page } from '$app/state';
	import Pager from '#lib/Pager.svelte';
	import DateRange from '#lib/DateRange.svelte';
	import Staff from '#lib/Staff.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { loadQueue } from '#lib/server/case-queue.js';
	import { shownStatuses } from './status.js';

	let { data, form }: { data: Awaited<ReturnType<typeof loadQueue>>; form?: { error?: string; nothing?: boolean } | null } = $props();
	const home = $derived(data.kind === 'citizens' ? '/citizens' : '/applications');
	const { t, f, status } = $derived(i18n(page.data.locale));
	const now = new Date();
	const statuses = ['UnderReview', 'Resubmitted', 'UnderReconsideration', 'InformationRequested', 'AwaitingPayment', 'InAssessment', 'Granted', 'AwaitingSupervisor', 'Suspended', 'Revoked', 'Refused', 'Withdrawn'];
	const risks = ['low', 'medium', 'high', 'critical'];
	const views = ['all', 'mine', 'unclaimed'];

	/** The same list with one parameter changed; the page number starts again. */
	const withParam = (changes: Record<string, string>) => {
		const q = new URLSearchParams(page.url.search);
		for (const [k, v] of Object.entries(changes)) (v ? q.set(k, v) : q.delete(k));
		q.delete('page');
		return `?${q}`;
	};
	// OP item 5: Received, Decision due, Risk and Status sort on the server; a second click turns the order round.
	const sortColumn = (label: string, key: string) => {
		const current = data.filters.sort === key ? (data.filters.dir === 'desc' ? 'desc' : 'asc') : null;
		return { label, href: withParam({ sort: key, dir: current === 'asc' ? 'desc' : 'asc' }), sorted: current as 'asc' | 'desc' | null };
	};
	const riskVariant = (level: string) => (level === 'low' ? 'secondary' : level === 'medium' ? 'warning' : 'destructive');
</script>

<div class="grid gap-4">
	<PageHeader title={t(`nav.${data.kind}`)} subtitle={t(`apps.description.${data.kind}`)} icon={data.kind === 'citizens' ? House : FileText}>
		{#snippet actions()}
			{#if data.claimable}
				<form method="POST" action="?/claimNext"><Button type="submit"><Hand />{t('apps.claimNext')}</Button></form>
			{/if}
		{/snippet}
	</PageHeader>
	{#if form?.nothing}<Alert>{t('apps.claimNext.none')}</Alert>{/if}
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	<FilterLinks label={t('apps.views')} items={views.map((v) => ({ label: t(`apps.view.${v}`), href: withParam({ view: v === 'all' ? '' : v }), active: (data.filters.view || 'all') === v }))} />
	<FilterCard submitLabel={t('ui.search')} resetLabel={t('ui.reset')} resetHref={home}>
		<input type="hidden" name="view" value={data.filters.view} />
		<input type="hidden" name="sort" value={data.filters.sort} />
		<input type="hidden" name="dir" value={data.filters.dir} />
		<Label>{t('apps.search.number')}<Input name="number" value={data.filters.number} autocomplete="off" /><span class="text-xs font-normal text-muted-foreground">{t('apps.search.numberHint')}</span></Label>
		<Label>{t('apps.search.passport')}<Input name="passport" value={data.filters.passport} autocomplete="off" /></Label>
		<Label>{t('apps.search.name')}<Input name="name" value={data.filters.name} autocomplete="off" /><span class="text-xs font-normal text-muted-foreground">{t('apps.search.nameHint')}</span></Label>
		<Label>{t('apps.nationality')}<Input name="nationality" value={data.filters.nationality} maxlength={3} class="uppercase" /></Label>
		<Label>{t('apps.status')}<Select name="status" value={data.filters.status}><option value="">{t('apps.all')}</option>{#each statuses as s (s)}<option value={s}>{status(s)}</option>{/each}</Select></Label>
		<Label>{t('apps.type')}<Select name="type" value={data.filters.type}><option value="">{t('apps.all')}</option><option value="new">{t('apps.type.new')}</option><option value="renewal">{t('apps.type.renewal')}</option></Select></Label>
		<Label>{t('apps.risk')}<Select name="risk" value={data.filters.risk}><option value="">{t('apps.all')}</option>{#each risks as r (r)}<option value={r}>{t(`risk.level.${r}`)}</option>{/each}</Select></Label>
		<DateRange range={data.range} />
		<div class="flex flex-wrap items-center gap-x-6 gap-y-2 text-sm sm:col-span-2 lg:col-span-3 xl:col-span-4">
			<label class="flex items-center gap-2"><input type="checkbox" name="overdue" value="true" checked={data.filters.overdue === 'true'} />{t('apps.filter.overdue')}</label>
			<label class="flex items-center gap-2"><input type="checkbox" name="expedited" value="true" checked={data.filters.expedited === 'true'} />{t('apps.filter.expedited')}</label>
		</div>
	</FilterCard>
	<Table columns={[t('apps.number'), t('apps.applicant'), t('apps.type'), t('apps.nationality'), sortColumn(t('apps.risk'), 'risk'), sortColumn(t('apps.received'), 'received'), sortColumn(t('apps.status'), 'status'), sortColumn(t('apps.due'), 'due'), t('apps.claimedBy')]}>
		{#each data.cases as c (c.id)}
			<tr>
				<td>
					<a class="font-mono whitespace-nowrap text-primary hover:underline" href={`/applications/${c.id}`}>{c.applicationNumber}</a>
					{#if c.expedited}<Badge variant="warning">{t('apps.expedited')}</Badge>{/if}
					{#if c.firstApprover}<Badge variant="outline">{t('apps.firstApprover')}</Badge>{/if}
					{#if c.priority}<Badge variant="outline">{t('apps.priority')}</Badge>{/if}
					{#if c.openTaskStep === 'employer-change'}<Badge variant="warning">{t('apps.employerChange')}</Badge>{/if}
				</td>
				<td><bdi>{c.applicantName}</bdi></td>
				<td>{#if c.renewal != null}<Badge variant={c.renewal ? 'default' : 'secondary'}>{t(c.renewal ? 'apps.type.renewal' : 'apps.type.new')}</Badge>{/if}</td>
				<td>{c.nationality}</td>
				<td>{#if c.riskLevel}<Badge variant={riskVariant(c.riskLevel) as never}>{t(`risk.level.${c.riskLevel}`)}</Badge>{/if}</td>
				<td>{f.dateTime(c.receivedAt)}</td>
				<td><span class="flex flex-wrap gap-1">{#each shownStatuses(c) as x (x)}<Badge variant={statusVariant(x) as never}>{status(x)}</Badge>{/each}</span></td>
				<td>{#if c.decisionDueAt}<span>{f.dateTime(c.decisionDueAt)}</span>{#if !c.decisionPausedAt && new Date(c.decisionDueAt) < now}<Badge variant="destructive">{t('apps.overdue')}</Badge>{/if}{/if}</td>
				<td>{#if c.claimant}<Staff who={c.claimant} />{:else if c.openTaskId}{t('apps.unclaimed')}{/if}</td>
			</tr>
		{:else}
			<tr><td colspan="9" class="py-6 text-center text-muted-foreground">{t('apps.none')}</td></tr>
		{/each}
	</Table>
	<Pager page={data.paging.page} size={data.paging.size} total={data.paging.total} />
</div>
