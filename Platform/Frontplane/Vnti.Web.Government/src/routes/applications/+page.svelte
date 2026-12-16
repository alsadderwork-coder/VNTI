<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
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
	<div class="flex flex-wrap items-center justify-between gap-2">
		<h1 class="text-2xl font-semibold">{t('apps.title')}</h1>
		<div class="flex flex-wrap gap-1">
			{#each filters as s (s)}
				<Button size="sm" variant={data.status === s ? 'default' : 'outline'} href={s ? `?status=${s}` : '?'}>{s ? status(s) : t('apps.all')}</Button>
			{/each}
		</div>
	</div>
	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">{t('apps.number')}</th><th>{t('apps.applicant')}</th><th>{t('apps.nationality')}</th><th>{t('apps.product')}</th><th>{t('apps.received')}</th><th>{t('apps.status')}</th><th>{t('apps.due')}</th><th>{t('apps.claimedBy')}</th></tr>
				</thead>
				<tbody>
					{#each data.cases as c (c.id)}
						<tr class="border-t hover:bg-muted/50">
							<td class="py-2"><a class="font-mono underline" href={`/applications/${c.id}`}>{c.applicationNumber}</a>{#if c.expedited}<Badge variant="warning" class="ms-2">{t('apps.expedited')}</Badge>{/if}{#if c.priority}<Badge variant="outline" class="ms-2">{t('apps.priority')}</Badge>{/if}{#if c.openTaskStep === 'employer-change'}<Badge variant="warning" class="ms-2">{t('apps.employerChange')}</Badge>{/if}</td>
							<td dir="auto">{c.applicantName}</td>
							<td>{c.nationality}</td>
							<td>{c.productCode} v{c.productVersion}</td>
							<td>{f.dateTime(c.receivedAt)}</td>
							<td><Badge variant={statusVariant(c.status) as never}>{status(c.status)}</Badge></td>
							<td class="text-xs">{#if c.decisionDueAt}{f.dateTime(c.decisionDueAt)}{#if new Date(c.decisionDueAt) < now}<Badge variant="destructive" class="ms-1">{t('apps.overdue')}</Badge>{/if}{/if}</td>
							<td class="text-xs">{c.claimedBy ?? (c.openTaskId ? t('apps.unclaimed') : '')}</td>
						</tr>
					{:else}
						<tr><td colspan="8" class="py-6 text-center text-muted-foreground">{t('apps.none')}</td></tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
	<Pager page={data.paging.page} size={data.paging.size} total={data.paging.total} />
</div>
