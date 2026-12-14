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
	import Alert from '@vnti/ui/alert.svelte';
	import type { CatalogueItem } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	let chosen = $state<string[]>([]);
	let expedite = $state<Record<string, boolean>>({});

	const key = (item: CatalogueItem) => `${item.destination}:${item.productCode}`;
	const total = (item: CatalogueItem) =>
		item.publication.fees
			.filter((f) => f.appliesWhen === 'always' || (expedite[key(item)] && f.appliesWhen === 'expedited'))
			.reduce((sum, f) => sum + f.amount, 0);
	const inputType = (kind: string) => (kind === 'number' ? 'number' : kind === 'date' ? 'date' : 'text');
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">Apply</h1>
		<p class="text-sm text-muted-foreground">One submission creates a separate application for each destination you choose. Each destination decides on its own, under its own law.</p>
	</div>

	{#if data.profileStatus !== 'Active'}
		<Alert variant="destructive" title="Profile not ready">Complete your <a class="underline" href="/profile">profile</a> and identity verification before applying.</Alert>
	{/if}
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}

	<form method="POST" class="grid gap-6">
		{#each data.catalogue as item (key(item))}
			<Card>
				<CardHeader>
					<label class="flex items-start gap-3">
						<input type="checkbox" name="product" value={key(item)} bind:group={chosen} class="mt-1 size-4" />
						<div class="grid gap-1">
							<CardTitle>{item.destination}: {item.name}</CardTitle>
							<CardDescription>{item.publication.description}</CardDescription>
							<div class="flex flex-wrap gap-2 pt-1">
								<Badge variant="outline">Valid {item.publication.validityDays} days</Badge>
								<Badge variant="outline">Stay up to {item.publication.maxStayDays} days</Badge>
								<Badge variant="outline">Version {item.version}</Badge>
							</div>
						</div>
					</label>
				</CardHeader>
				{#if chosen.includes(key(item))}
					<CardContent class="grid gap-4">
						<div class="grid gap-4 sm:grid-cols-2">
							{#each item.publication.questions as q (q.id)}
								<Label>{q.label}{q.required ? '' : ' (optional)'}
									<Input name={`${key(item)}:${q.id}`} type={inputType(q.kind)} required={q.required} step={q.kind === 'number' ? 'any' : undefined} />
								</Label>
							{/each}
						</div>
						<div class="rounded-md border bg-muted/30 p-3 text-sm">
							<div class="mb-2 font-medium">Fees ({item.publication.currency})</div>
							{#each item.publication.fees as fee (fee.code)}
								<div class="flex justify-between" class:text-muted-foreground={fee.appliesWhen === 'expedited' && !expedite[key(item)]}>
									<span>{fee.label}{fee.appliesWhen === 'expedited' ? ' (if expedited)' : ''}</span><span>{fee.amount.toFixed(2)}</span>
								</div>
							{/each}
							<div class="mt-2 flex justify-between border-t pt-2 font-medium"><span>Total</span><span>{total(item).toFixed(2)}</span></div>
							<p class="mt-2 text-xs text-muted-foreground">The destination confirms the final quote after it receives your application.</p>
						</div>
						{#if item.publication.expediteAvailable}
							<label class="flex items-center gap-2 text-sm">
								<input type="checkbox" name={`${key(item)}:expedite`} bind:checked={expedite[key(item)]} class="size-4" /> Expedited processing (paid; does not change the decision criteria)
							</label>
						{/if}
					</CardContent>
				{/if}
			</Card>
		{:else}
			<Alert>No destination has published a product yet.</Alert>
		{/each}

		{#if data.catalogue.length}
			<Card>
				<CardContent class="grid gap-4 pt-5">
					<label class="flex items-start gap-2 text-sm">
						<input type="checkbox" name="consent" required class="mt-0.5 size-4" />
						<span>I consent to VNTI sending each chosen destination my personal details, passport data and verification results needed for its product. Raw biometric data is not shared.</span>
					</label>
					<div><Button type="submit" disabled={chosen.length === 0 || data.profileStatus !== 'Active'}>Submit {chosen.length || ''} application{chosen.length === 1 ? '' : 's'}</Button></div>
				</CardContent>
			</Card>
		{/if}
	</form>
</div>
