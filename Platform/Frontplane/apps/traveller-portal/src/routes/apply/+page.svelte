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
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	let chosen = $state<string[]>([]);
	let expedite = $state<Record<string, boolean>>({});
	const { t, f } = $derived(i18n(data.locale));

	const key = (item: CatalogueItem) => `${item.destination}:${item.productCode}`;
	const total = (item: CatalogueItem) =>
		item.publication.fees
			.filter((f) => f.appliesWhen === 'always' || (expedite[key(item)] && f.appliesWhen === 'expedited'))
			.reduce((sum, f) => sum + f.amount, 0);
	const allKeys = $derived(data.catalogue.map(key));
	const attestationLabel = (mode: string | null | undefined) => (mode === 'required' ? t('apply.attestationRequired') : mode === 'accepted' ? t('apply.attestationAccepted') : null);
	const accepted = (item: CatalogueItem) => (item.publication.travelDocuments?.length ? item.publication.travelDocuments : ['P']);
	const documentChoices = (item: CatalogueItem) => accepted(item).filter((d) => data.heldDocuments.includes(d));
	const inputType = (kind: string) => (kind === 'number' ? 'number' : kind === 'date' ? 'date' : 'text');
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('apply.title')}</h1>
		<p class="text-sm text-muted-foreground">{t('apply.lead')}</p>
	</div>

	{#if data.profileStatus !== 'Active'}
		<Alert variant="destructive" title={t('apply.notReady.title')}>{t('apply.notReady.before')} <a class="underline" href="/profile">{t('apply.notReady.link')}</a> {t('apply.notReady.after')}</Alert>
	{/if}
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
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
			<Card>
				<CardHeader>
					<label class="flex items-start gap-3">
						<input type="checkbox" name="product" value={key(item)} bind:group={chosen} class="mt-1 size-4" aria-label={`${item.destination}: ${item.name}`} />
						<div class="grid gap-1">
							<CardTitle>{item.destination}: {item.name}</CardTitle>
							<CardDescription>{item.publication.description}</CardDescription>
							<div class="flex flex-wrap gap-2 pt-1">
								<Badge variant="outline">{t('apply.validDays', { days: item.publication.validityDays })}</Badge>
								<Badge variant="outline">{t('apply.stayDays', { days: item.publication.maxStayDays })}</Badge>
								<Badge variant="outline">{t('apply.version', { version: item.version })}</Badge>
								{#if item.publication.benefits?.fastTrackLanes}<Badge variant="success">{t('apply.fastTrack')}</Badge>{/if}
								{#if item.publication.kind === 'laneEnrolment'}<Badge variant="outline">{t('apply.laneEnrolment')}</Badge>{/if}
								{#if item.publication.nationalAuthorisation === 'linked'}<Badge variant="outline">{t('apply.nationallyLinked')}</Badge>{/if}
								{#if accepted(item).includes('ID')}<Badge variant="outline">{t('apply.idCardAccepted')}</Badge>{/if}
								{#if attestationLabel(item.publication.homeAttestation)}<Badge variant="outline">{attestationLabel(item.publication.homeAttestation)}</Badge>{/if}
								{#if item.publication.identity?.employer}<Badge variant="outline">{item.publication.identity.employerRequired ? t('apply.employerRequired') : t('apply.employerShared')}</Badge>{/if}
							</div>
						</div>
					</label>
				</CardHeader>
				{#if chosen.includes(key(item))}
					<CardContent class="grid gap-4">
						{#if documentChoices(item).length > 1}
							<Label>{t('apply.travelDocument')}
								<select name={`${key(item)}:travelDocument`} class="h-9 rounded-md border bg-background px-3 text-sm">
									{#each documentChoices(item) as d (d)}<option value={d}>{d === 'ID' ? t('apply.travelDocument.id') : t('apply.travelDocument.passport')}</option>{/each}
								</select>
							</Label>
						{:else if documentChoices(item).length === 1}
							<input type="hidden" name={`${key(item)}:travelDocument`} value={documentChoices(item)[0]} />
						{/if}
						<div class="grid gap-4 sm:grid-cols-2">
							{#each item.publication.questions as q (q.id)}
								<Label>{q.label}{q.required ? '' : ` ${t('apply.optional')}`}
									<Input name={`${key(item)}:${q.id}`} type={inputType(q.kind)} required={q.required} step={q.kind === 'number' ? 'any' : undefined} />
								</Label>
							{/each}
						</div>
						<div class="rounded-md border bg-muted/30 p-3 text-sm">
							<div class="mb-2 font-medium">{t('apply.fees', { currency: item.publication.currency })}</div>
							{#each item.publication.fees as fee (fee.code)}
								<div class="flex justify-between" class:text-muted-foreground={fee.appliesWhen === 'expedited' && !expedite[key(item)]}>
									<span>{fee.label}{fee.appliesWhen === 'expedited' ? ` ${t('apply.ifExpedited')}` : ''}</span><span>{f.number(fee.amount)}</span>
								</div>
							{/each}
							<div class="mt-2 flex justify-between border-t pt-2 font-medium"><span>{t('apply.total')}</span><span>{f.money(total(item), item.publication.currency)}</span></div>
							<p class="mt-2 text-xs text-muted-foreground">{t('apply.quoteNote')}</p>
						</div>
						{#if item.publication.expediteAvailable}
							<label class="flex items-center gap-2 text-sm">
								<input type="checkbox" name={`${key(item)}:expedite`} bind:checked={expedite[key(item)]} class="size-4" /> {t('apply.expedite')}
							</label>
						{/if}
						<label class="flex items-center gap-2 text-sm">
							<input type="checkbox" name={`${key(item)}:priority`} class="size-4" /> {t('apply.priority')}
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

		{#if data.catalogue.length}
			<Card>
				<CardContent class="grid gap-4 pt-5">
					<label class="flex items-start gap-2 text-sm">
						<input type="checkbox" name="consent" required class="mt-0.5 size-4" />
						<span>{t('apply.consent')}</span>
					</label>
					<div><Button type="submit" disabled={chosen.length === 0 || data.profileStatus !== 'Active'}>{chosen.length === 0 ? t('apply.submitNone') : chosen.length === 1 ? t('apply.submitOne') : t('apply.submitMany', { count: chosen.length })}</Button></div>
				</CardContent>
			</Card>
		{/if}
	</form>
</div>
