<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { label, statusVariant, when } from '#lib/index.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const filters = ['', 'UnderReview', 'UnderReconsideration', 'InformationRequested', 'AwaitingPayment', 'InAssessment', 'Granted', 'Refused', 'Withdrawn'];
</script>

<div class="grid gap-4">
	<div class="flex flex-wrap items-center justify-between gap-2">
		<h1 class="text-2xl font-semibold">Applications</h1>
		<div class="flex flex-wrap gap-1">
			{#each filters as f (f)}
				<Button size="sm" variant={data.status === f ? 'default' : 'outline'} href={f ? `?status=${f}` : '?'}>{f ? label(f) : 'All'}</Button>
			{/each}
		</div>
	</div>
	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-left text-muted-foreground">
					<tr><th class="py-1">Number</th><th>Applicant</th><th>Nationality</th><th>Product</th><th>Received</th><th>Status</th><th>Claimed by</th></tr>
				</thead>
				<tbody>
					{#each data.cases as c (c.id)}
						<tr class="border-t hover:bg-muted/50">
							<td class="py-2"><a class="font-mono underline" href={`/applications/${c.id}`}>{c.applicationNumber}</a>{#if c.expedited}<Badge variant="warning" class="ml-2">Expedited</Badge>{/if}</td>
							<td>{c.applicantName}</td>
							<td>{c.nationality}</td>
							<td>{c.productCode} v{c.productVersion}</td>
							<td>{when(c.receivedAt)}</td>
							<td><Badge variant={statusVariant(c.status) as never}>{label(c.status)}</Badge></td>
							<td class="text-xs">{c.claimedBy ?? (c.openTaskId ? 'Unclaimed' : '')}</td>
						</tr>
					{:else}
						<tr><td colspan="7" class="py-6 text-center text-muted-foreground">No applications.</td></tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
</div>
