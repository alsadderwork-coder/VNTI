<script lang="ts">
	import { FileText } from '@lucide/svelte';
	import FilterLinks from '@vnti/ui/filter-links.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { statusVariant } from '#lib/index.js';
	import { page } from '$app/state';
	import Pager from '#lib/Pager.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	const now = new Date();
	const filters = ['', 'UnderReview', 'UnderReconsideration', 'InformationRequested', 'AwaitingPayment', 'InAssessment', 'Granted', 'Refused', 'Withdrawn'];
</script>

<div class="grid gap-4">
	<PageHeader title={t('apps.title')} subtitle={t('apps.description')} icon={FileText} />
	<FilterLinks label={t('apps.status')} items={filters.map((s) => ({ label: s ? status(s) : t('apps.all'), href: s ? `?status=${s}` : '?', active: data.status === s }))} />
	<Table columns={[t('apps.number'), t('apps.applicant'), t('apps.nationality'), t('apps.product'), t('apps.received'), t('apps.status'), t('apps.due'), t('apps.claimedBy')]}>
		{#each data.cases as c (c.id)}
			<tr>
				<td>
					<a class="font-mono whitespace-nowrap text-primary hover:underline" href={`/applications/${c.id}`}>{c.applicationNumber}</a>
					{#if c.expedited}<Badge variant="warning">{t('apps.expedited')}</Badge>{/if}
					{#if c.priority}<Badge variant="outline">{t('apps.priority')}</Badge>{/if}
					{#if c.riskLevel && c.riskLevel !== 'low'}<Badge variant={c.riskLevel === 'medium' ? 'warning' : 'destructive'}>{t(`risk.level.${c.riskLevel}`)}</Badge>{/if}
					{#if c.openTaskStep === 'employer-change'}<Badge variant="warning">{t('apps.employerChange')}</Badge>{/if}
				</td>
				<td><bdi>{c.applicantName}</bdi></td>
				<td>{c.nationality}</td>
				<td><span><span class="whitespace-nowrap">{c.productCode}</span> v{c.productVersion}</span></td>
				<td>{f.dateTime(c.receivedAt)}</td>
				<td><Badge variant={statusVariant(c.status) as never}>{status(c.status)}</Badge></td>
				<td>{#if c.decisionDueAt}<span>{f.dateTime(c.decisionDueAt)}</span>{#if new Date(c.decisionDueAt) < now}<Badge variant="destructive">{t('apps.overdue')}</Badge>{/if}{/if}</td>
				<td>{c.claimedBy ?? (c.openTaskId ? t('apps.unclaimed') : '')}</td>
			</tr>
		{:else}
			<tr><td colspan="8" class="py-10 text-center text-muted-foreground">{t('apps.none')}</td></tr>
		{/each}
	</Table>
	<Pager page={data.paging.page} size={data.paging.size} total={data.paging.total} />
</div>
