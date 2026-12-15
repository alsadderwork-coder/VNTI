<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f } = $derived(i18n(data.locale));
	const card = $derived(data.card);
</script>

<div class="grid gap-6">
	<div class="flex items-center justify-between print:hidden">
		<div>
			<h1 class="text-2xl font-semibold">{t('card.title')}</h1>
			<p class="text-sm text-muted-foreground">{t('card.lead')}</p>
		</div>
		{#if card?.destinations.length}<Button variant="outline" onclick={() => window.print()}>{t('card.print')}</Button>{/if}
	</div>

	{#if !card}
		<Alert>{t('card.noProfile')} <a class="underline" href="/profile">{t('nav.profile')}</a></Alert>
	{:else}
		<Card class="mx-auto w-full max-w-xl border-2">
			<CardHeader>
				<div class="flex items-start justify-between gap-4">
					<div>
						<CardTitle class="text-xl">{card.surname}, {card.givenNames}</CardTitle>
						<CardDescription>
							{t('card.born', { when: f.date(card.dateOfBirth) })} · {card.nationality}
						</CardDescription>
					</div>
					<span class="text-xs font-semibold tracking-widest text-muted-foreground">VNTI</span>
				</div>
			</CardHeader>
			<CardContent class="grid gap-4 text-sm">
				{#if card.documentNumberMasked}
					<div class="flex justify-between border-b pb-2">
						<span class="text-muted-foreground">{t('card.passport')}</span>
						<span dir="ltr">{card.documentIssuingCountry} {card.documentNumberMasked}{card.documentExpiresOn ? ` · ${f.date(card.documentExpiresOn)}` : ''}</span>
					</div>
				{/if}
				{#if card.homeAttestationCountry}
					<div class="flex justify-between border-b pb-2">
						<span class="text-muted-foreground">{t('card.attestation')}</span>
						<span>{card.homeAttestationCountry}{card.homeAttestationExpiresAt ? ` · ${t('card.until', { when: f.date(card.homeAttestationExpiresAt) })}` : ''}</span>
					</div>
				{/if}
				{#each card.destinations as d (d.destination + d.productCode)}
					<div class="grid gap-1 rounded-md border p-3">
						<div class="flex items-center justify-between gap-2">
							<span class="text-base font-semibold">{d.destination}</span>
							<div class="flex gap-1">
								{#if d.fastTrack}<Badge variant="success">{t('card.fastTrack')}</Badge>{/if}
								<Badge variant="outline">{d.productCode}</Badge>
							</div>
						</div>
						<div class="flex justify-between text-xs text-muted-foreground">
							<span dir="ltr">{d.authorisationReference ?? ''}</span>
							<span>{d.validUntil ? t('card.until', { when: f.date(d.validUntil) }) : ''}</span>
						</div>
						{#if d.fastTrack && d.fastTrackLanes}<p class="text-xs">{d.fastTrackLanes}</p>{/if}
					</div>
				{:else}
					<p class="text-muted-foreground">{t('card.none')}</p>
				{/each}
				<p class="text-xs text-muted-foreground">{t('card.note', { when: f.dateTime(card.generatedAt) })}</p>
			</CardContent>
		</Card>
	{/if}
</div>
