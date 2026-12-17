<script lang="ts">
	import { IdCard, Printer } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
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

	let { data, form }: PageProps = $props();
	const { t, country, f } = $derived(i18n(data.locale));
	const card = $derived(data.card);
	const issued = $derived(card?.card ?? null);
	const openOrder = $derived(issued?.printOrders.find((o) => ['Requested', 'Submitted', 'Printed', 'Dispatched'].includes(o.status)) ?? null);
</script>

<div class="grid gap-6">
	<PageHeader title={t('card.title')} subtitle={t('card.lead')} icon={IdCard}>
		{#snippet actions()}{#if card?.destinations.length}<Button variant="outline" onclick={() => window.print()}><Printer />{t('card.print')}</Button>{/if}{/snippet}
	</PageHeader>

	{#if !card}
		<Alert>{t('card.noProfile')} <a class="underline" href="/profile">{t('nav.profile')}</a></Alert>
	{:else}
		{#if issued}
			<!-- ADR-035: VNTI's own card design in ID-1 proportions (85.60 x 53.98 mm); no programme logo or artwork. -->
			<section class="grid gap-4" aria-labelledby="vnti-card">
				<h2 id="vnti-card" class="text-lg font-semibold">{t('card.issued.title')}</h2>
				<div class="flex flex-wrap justify-center gap-6">
					<!-- The card always reads from the left; each translated text on it keeps its own direction. -->
					<div class="relative aspect-[85.6/53.98] w-full max-w-sm overflow-hidden rounded-2xl bg-gradient-to-br from-emerald-900 to-teal-700 p-4 text-white shadow-soft print:shadow-none" dir="ltr">
						<div class="flex items-start justify-between text-[0.65rem] font-semibold tracking-widest uppercase">
							<span><bdi>{t('card.issued.name')}</bdi></span>
							<span>{issued.homeCountry}</span>
						</div>
						<div class="mt-3 flex gap-3">
							<div class="flex aspect-[4/5] w-20 shrink-0 items-center justify-center rounded border border-dashed border-white/60 text-center text-[0.55rem] text-white/80"><bdi>{t('card.issued.photo')}</bdi></div>
							<dl class="grid content-start gap-0.5 text-xs leading-tight">
								<dt class="text-[0.55rem] text-white/70 uppercase">{t('card.issued.surname')}</dt>
								<dd class="font-semibold">{card.surname}</dd>
								<dt class="text-[0.55rem] text-white/70 uppercase">{t('card.issued.givenNames')}</dt>
								<dd>{card.givenNames}</dd>
								<dt class="text-[0.55rem] text-white/70 uppercase">{t('card.issued.bornNationality')}</dt>
								<dd>{f.date(card.dateOfBirth)} · {card.nationality}</dd>
								{#if card.documentNumberMasked}
									<dt class="text-[0.55rem] text-white/70 uppercase">{t('card.passport')}</dt>
									<dd>{card.documentIssuingCountry} {card.documentNumberMasked}</dd>
								{/if}
							</dl>
						</div>
						<div class="absolute inset-x-4 bottom-3 flex items-end justify-between">
							<span class="font-mono text-sm tracking-wider">{issued.cardNumber}</span>
							<span class="text-[0.6rem]"><bdi>{t('card.until', { when: f.date(issued.validUntil) })}</bdi></span>
						</div>
					</div>
					<div class="relative aspect-[85.6/53.98] w-full max-w-sm overflow-hidden rounded-2xl border bg-muted p-4 text-xs shadow-soft print:shadow-none" dir="ltr">
						<p class="mb-2 text-[0.65rem] font-semibold tracking-widest uppercase"><bdi>{t('card.issued.back')}</bdi></p>
						<table class="w-full">
							<tbody>
								{#each card.destinations as d (d.destination + d.productCode)}
									<tr class="border-b last:border-0">
										<td class="py-0.5 font-semibold">{d.destination}</td>
										<td class="py-0.5">{d.fastTrack ? t('card.fastTrack') : ''}</td>
										<td class="py-0.5 text-end">{d.validUntil ? f.date(d.validUntil) : ''}</td>
									</tr>
								{/each}
							</tbody>
						</table>
						<p class="absolute inset-x-4 bottom-3 text-[0.55rem] text-muted-foreground"><bdi>{t('card.issued.backNote')}</bdi></p>
					</div>
				</div>
				<div class="mx-auto grid w-full max-w-3xl gap-2 text-sm print:hidden">
					{#if !issued.physicalCards}
						<p class="text-muted-foreground">{t('card.issued.walletOnly')}</p>
					{:else}
						{#each issued.printOrders as o (o.id)}
							<div class="flex flex-wrap items-center justify-between gap-2 rounded-lg border p-3">
								<span>{t(o.reason === 'reprint' ? 'card.issued.reprint' : 'card.issued.firstIssue', { version: o.cardVersion })}</span>
								<span class="text-xs text-muted-foreground">{f.dateTime(o.updatedAt)}{o.detail ? ` · ${o.detail}` : ''}</span>
								<Badge variant={o.status === 'Failed' ? 'destructive' : o.status === 'Delivered' ? 'success' : 'outline'}>{t(`card.print.${o.status}`)}</Badge>
							</div>
						{:else}
							<p class="text-muted-foreground">{t('card.issued.noOrders')}</p>
						{/each}
						{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
						{#if form?.reprinted}<Alert>{t('card.issued.reprintRequested')}</Alert>{/if}
						<form method="POST" action="?/reprint">
							<Button type="submit" variant="outline" disabled={!issued.canReprint || openOrder !== null}>{t('card.issued.requestReprint')}</Button>
						</form>
					{/if}
				</div>
			</section>
		{/if}
		<Card class="mx-auto w-full max-w-xl">
			<CardHeader>
						<CardTitle class="text-xl">{card.surname}, {card.givenNames}</CardTitle>
						<CardDescription>
							{t('card.born', { when: f.date(card.dateOfBirth) })} · {card.nationality}
						</CardDescription>
				{#snippet actions()}<span class="text-xs font-semibold tracking-widest text-muted-foreground">VNTI</span>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-4 text-sm">
				{#if card.documentNumberMasked}
					<div class="flex flex-wrap justify-between gap-x-4 gap-y-1 border-b pb-2">
						<span class="text-muted-foreground">{t('card.passport')}</span>
						<span dir="ltr">{card.documentIssuingCountry} {card.documentNumberMasked}{card.documentExpiresOn ? ` · ${f.date(card.documentExpiresOn)}` : ''}</span>
					</div>
				{/if}
				{#if card.homeAttestationCountry}
					<div class="flex flex-wrap justify-between gap-x-4 gap-y-1 border-b pb-2">
						<span class="text-muted-foreground">{t('card.attestation')}</span>
						<span>{card.homeAttestationCountry}{card.homeAttestationExpiresAt ? ` · ${t('card.until', { when: f.date(card.homeAttestationExpiresAt) })}` : ''}</span>
					</div>
				{/if}
				{#each card.destinations as d (d.destination + d.productCode)}
					<div class="grid gap-1 rounded-lg border p-3">
						<div class="flex flex-wrap items-center justify-between gap-2">
							<span class="text-base font-semibold">{country(d.destination)}</span>
							<div class="flex gap-1">
								{#if d.fastTrack}<Badge variant="success">{t('card.fastTrack')}</Badge>{/if}
								<Badge variant="outline">{d.productCode}</Badge>
							</div>
						</div>
						<div class="flex flex-wrap justify-between gap-x-4 text-xs text-muted-foreground">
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
