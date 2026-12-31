<!--
	The traveller's issued card (ADR-096, ADR-098), in ID-1 proportions (85.60 x 53.98 mm): photo, flag of the nationality,
	name in the order of the passport, number and end on the front; the countries that approved on the back, behind the
	round button. The card reads from the left; each translated text keeps its own direction. Sizes follow the card's width.
-->
<script lang="ts">
	import { RefreshCw } from '@lucide/svelte';
	import { alpha2Of } from '@vnti/ui/countries';
	import { flagOf } from '@vnti/ui/flags';
	import { countryName, type Locale } from '@vnti/ui/i18n';
	import { cn } from '@vnti/ui/utils';
	import { i18n } from '#lib/i18n.js';
	import type { CombinedCard } from '#lib/types.js';

	/** `turns` off: only the front, for a card that is itself a link. */
	let { card, locale, turns = true, class: className }: { card: CombinedCard; locale: Locale; turns?: boolean; class?: string } = $props();
	const { t, f, country } = $derived(i18n(locale));
	const issued = $derived(card.card);
	const holder = $derived(`${card.givenNames} ${card.surname}`.trim());
	const alpha2 = $derived(alpha2Of(card.nationality));
	const flag = $derived(flagOf(alpha2));
	let back = $state(false);
</script>

{#snippet turn()}
	{#if turns}
		<button type="button" aria-label={t('card.turn')} title={t('card.turn')} onclick={() => (back = !back)} class="absolute end-[3.5cqw] bottom-[3.5cqw] z-10 flex size-12 items-center justify-center rounded-full border border-white/50 bg-white/15 outline-none hover:bg-white/25 focus-visible:ring-[3px] focus-visible:ring-white print:hidden"><RefreshCw class="size-6" /></button>
	{/if}
{/snippet}

{#if issued}
	<div class={cn('card-box', className)} dir="ltr">
		<div class={['card-turn', back && 'turned']}>
			<section class="face" inert={back} aria-label={t('card.issued.name')}>
				<div class="flex h-full gap-[4cqw] p-[5cqw]">
					<div class="flex min-w-0 flex-1 flex-col">
						<p class="text-[4.2cqw] font-bold"><bdi>{t('card.issued.name')}</bdi></p>
						<p class="mt-[2.5cqw] flex items-center gap-[2.5cqw] text-[4.2cqw] font-semibold">
							{#if flag}<img src={flag} alt="" class="h-[8cqw] w-auto rounded-[1cqw] ring-1 ring-white/70" />{/if}<bdi class="min-w-0 truncate">{country(alpha2 ?? card.nationality)}</bdi>
						</p>
						<p class={['mt-auto line-clamp-3 leading-tight font-bold uppercase', holder.length > 34 ? 'text-[4.4cqw]' : 'text-[5.4cqw]']}><bdi>{holder}</bdi></p>
						<p class="mt-[1.5cqw] font-mono text-[4.4cqw] tracking-wide">{issued.cardNumber}</p>
						<p class="mt-[1cqw] text-[3.6cqw]"><bdi>{t('applications.validUntil', { when: f.endDate(issued.validUntil) })}</bdi></p>
					</div>
					{#if issued.photo}<img src={`/files/photos/${issued.photo}`} alt={t('card.photo')} class="aspect-[3/4] w-[24cqw] shrink-0 self-start rounded-[2.5cqw] bg-white/10 object-cover ring-2 ring-white/70" />{/if}
				</div>
				{@render turn()}
			</section>
			{#if turns}
				<section class="face back" inert={!back} aria-label={t('card.approved')}>
					<div class="flex h-full flex-col p-[5cqw]">
						<p class="pb-[1cqw] text-[4.2cqw] font-bold"><bdi>{t('card.approved')}</bdi></p>
						<!-- svelte-ignore a11y_no_noninteractive_tabindex -->
						<ul class="min-h-0 flex-1 overflow-y-auto pe-[1cqw] outline-none focus-visible:ring-2 focus-visible:ring-white" tabindex="0">
							{#each card.destinations as d (d.destination + d.productCode)}
								<li class="flex items-center gap-[2cqw] border-b border-white/25 py-[1.8cqw] text-[4cqw]">
									<bdi class="min-w-0 truncate font-semibold">{country(d.destination)}</bdi>
									{#if d.fastTrack}<span class="shrink-0 rounded-full bg-white/90 px-[2cqw] py-[0.4cqw] text-[3.2cqw] font-bold text-[#0d2b5e]"><bdi>{t('card.fastTrack')}</bdi></span>{/if}
									<span class="ms-auto shrink-0"><bdi>{f.endDate(d.validUntil)}</bdi></span>
								</li>
							{:else}
								<li class="py-[1.8cqw] text-[4cqw]"><bdi>{t('card.none')}</bdi></li>
							{/each}
						</ul>
						{#if card.documentNumberMasked}<p class="flex min-h-12 items-end pe-14 pt-[1.5cqw] text-[3.6cqw]"><span><bdi>{t('card.passport')}</bdi> {card.documentNumberMasked}</span></p>{/if}
					</div>
					{@render turn()}
				</section>
			{/if}
		</div>
	</div>
{/if}

<style>
	.card-box {
		container-type: inline-size;
		perspective: 1200px;
	}
	.card-turn {
		position: relative;
		aspect-ratio: 85.6 / 53.98;
		transform-style: preserve-3d;
		transition: transform 500ms cubic-bezier(0.16, 1, 0.3, 1);
	}
	.turned {
		transform: rotateY(180deg);
	}
	.face {
		position: absolute;
		inset: 0;
		overflow: hidden;
		border-radius: 5cqw;
		color: #fff;
		backface-visibility: hidden;
		background:
			repeating-radial-gradient(ellipse 60% 40% at 80% 55%, transparent 0 7%, rgb(255 255 255 / 0.1) 7% 7.4%),
			linear-gradient(135deg, #0d2b5e, #1d4ed8 60%, #0ea5e9);
		box-shadow: 0 20px 40px -18px rgb(2 6 23 / 0.6);
	}
	.back {
		transform: rotateY(180deg);
	}
	@media (prefers-reduced-motion: reduce) {
		.card-turn {
			transition: none;
		}
	}
</style>
