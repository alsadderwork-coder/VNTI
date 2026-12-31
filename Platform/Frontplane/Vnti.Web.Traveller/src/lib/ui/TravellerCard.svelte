<script lang="ts">
	import PassCard from '#lib/ui/PassCard.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CombinedCard } from '#lib/types.js';
	import type { Locale } from '@vnti/ui/i18n';

	/** The front of the traveller's issued card, on the card page and at the top of the profile (ADR-096). */
	let { card, locale, class: className }: { card: CombinedCard; locale: Locale; class?: string } = $props();
	const { t, f } = $derived(i18n(locale));
	const issued = $derived(card.card);
</script>

{#if issued}
	<PassCard
		class={className}
		title={t('pass.title')}
		subtitle={t('pass.subtitle')}
		holder={`${card.surname}, ${card.givenNames}`}
		number={issued.cardNumber}
		validUntil={t('card.until', { when: f.date(issued.validUntil.slice(0, 10)) })}
		photo={issued.photo ? { src: `/files/photos/${issued.photo}`, alt: t('card.photo') } : null}
		countries={card.destinations.map((d) => ({ code: d.destination }))} />
{/if}
