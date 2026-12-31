<script lang="ts">
	import { IdCard, Printer } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import TravellerCard from '#lib/ui/TravellerCard.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f } = $derived(i18n(data.locale));
	const issued = $derived(data.card?.card ?? null);
</script>

<!-- ADR-098 (Ahmad 31 December 2026): the card, turned with its button, and what can be done with it; nothing on it is repeated below. -->
<div class="grid gap-5">
	<PageHeader title={t('card.title')} icon={IdCard} />

	{#if !data.card}
		<Alert>{t('card.noProfile')} <a class="underline" href="/profile">{t('nav.profile')}</a></Alert>
	{:else if !issued}
		<EmptyState title={t('card.none')} icon={IdCard} />
	{:else}
		<div class="mx-auto grid w-full max-w-md gap-4 text-sm">
			<TravellerCard card={data.card} locale={data.locale} />
			{#each issued.printOrders as o (o.id)}
				<div class="flex flex-wrap items-center justify-between gap-2 rounded-lg border bg-card p-3 print:hidden">
					<span>{t(o.reason === 'reprint' ? 'card.issued.reprint' : 'card.issued.firstIssue', { version: o.cardVersion })}</span>
					<Badge variant={o.status === 'Failed' ? 'destructive' : o.status === 'Delivered' ? 'success' : 'outline'}>{t(`card.print.${o.status}`)}</Badge>
					<span class="w-full text-xs text-muted-foreground">{f.dateTime(o.updatedAt)}{o.detail ? ` · ${o.detail}` : ''}</span>
				</div>
			{/each}
			{#if issued.canOrder}<Button href="/card/order" variant="outline" size="lg" class="w-full print:hidden"><Printer />{t('card.order.button')}</Button>
			{:else if issued.orderBlocked === 'undecided'}<p class="text-center text-muted-foreground">{t('card.order.undecided')}</p>{/if}
		</div>
	{/if}
</div>
