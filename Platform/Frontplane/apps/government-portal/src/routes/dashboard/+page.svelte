<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { label, when } from '#lib/index.js';
	import type { CountRow } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const r = $derived(data.report);
	const hours = (h: number | null) => (h === null ? 'n/a' : h < 1 ? `${Math.round(h * 60)} min` : `${h.toFixed(1)} h`);
</script>

{#snippet counts(title: string, rows: CountRow[])}
	<Card>
		<CardHeader><CardTitle>{title}</CardTitle></CardHeader>
		<CardContent class="grid gap-1 text-sm">
			{#each rows as row (row.key)}
				<div class="flex justify-between"><span>{label(row.key)}</span><span class="font-medium tabular-nums">{row.count}</span></div>
			{:else}
				<div class="text-muted-foreground">None in this period.</div>
			{/each}
		</CardContent>
	</Card>
{/snippet}

<div class="grid gap-6">
	<div class="flex flex-wrap items-end justify-between gap-4">
		<div>
			<h1 class="text-2xl font-semibold">Operations dashboard</h1>
			<p class="text-sm text-muted-foreground">This destination only. Period {when(r.from)} to {when(r.to)}; queue, credential and messaging figures are current.</p>
		</div>
		<form method="GET" class="flex flex-wrap items-end gap-2">
			<Label>From<Input name="from" type="date" value={data.from} /></Label>
			<Label>To<Input name="to" type="date" value={data.to} /></Label>
			<Button type="submit" variant="outline">Apply</Button>
			<Button href={`/dashboard/export${data.query ? `?from=${data.from}&to=${data.to}` : ''}`} variant="outline">Download CSV</Button>
		</form>
	</div>

	<div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
		<Card><CardContent class="pt-5"><div class="text-sm text-muted-foreground">Applications received</div><div class="text-3xl font-semibold">{r.applicationsReceived}</div></CardContent></Card>
		<Card><CardContent class="pt-5"><div class="text-sm text-muted-foreground">Median time to decision</div><div class="text-3xl font-semibold">{hours(r.processingTime.medianHours)}</div><div class="text-xs text-muted-foreground">p90 {hours(r.processingTime.p90Hours)} · {r.processingTime.decided} decided</div></CardContent></Card>
		<Card><CardContent class="pt-5"><div class="text-sm text-muted-foreground">Review queue</div><div class="text-3xl font-semibold">{r.queue.openTasks}</div><div class="text-xs text-muted-foreground">{r.queue.unclaimed} unclaimed · oldest {hours(r.queue.oldestAgeHours)}</div></CardContent></Card>
		<Card><CardContent class="pt-5"><div class="text-sm text-muted-foreground">In automated assessment</div><div class="text-3xl font-semibold">{r.pendingExternalChecks}</div></CardContent></Card>
	</div>

	<div class="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
		{@render counts('Applications by status', r.applicationsByStatus)}
		{@render counts('Applications by product', r.applicationsByProduct)}
		{@render counts('Decisions', r.decisions)}
		{@render counts('Payments', r.payments)}
		{@render counts('Credentials (current)', r.credentials)}
		<Card>
			<CardHeader><CardTitle>Integration health</CardTitle><CardDescription>Checks completed and unavailable in the period. Unavailable never counts as clear.</CardDescription></CardHeader>
			<CardContent class="grid gap-1 text-sm">
				{#each r.integrations as i (i.checkKind)}
					<div class="flex justify-between gap-2">
						<span>{i.checkKind}</span>
						<span>{i.completed} ok {#if i.unavailable}<Badge variant="warning">{i.unavailable} unavailable</Badge>{/if}</span>
					</div>
				{:else}
					<div class="text-muted-foreground">No checks in this period.</div>
				{/each}
				<div class="mt-2 border-t pt-2 text-xs text-muted-foreground">
					Outgoing messages: {r.messaging.pending} pending, {r.messaging.retrying} retrying, {r.messaging.parked} parked
				</div>
			</CardContent>
		</Card>
	</div>
</div>
