<script lang="ts">
	import { buttonClass } from '@vnti/ui/button.svelte';
	import PotentialCountries from '@vnti/ui/potential-countries.svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
	const next = $derived(page.url.pathname + page.url.search);
</script>

<svelte:head><title>{data.research.meta.title}</title></svelte:head>

{#if data.account}
	<PotentialCountries data={data.research} locale={data.locale} />
{:else}
	<div class="min-h-screen">
		<header class="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-2 px-4 py-4">
			<a href="/login" class="flex items-center gap-3">
				<BrandMark />
				<span class="font-semibold tracking-tight">VNTI <span class="font-normal text-muted-foreground">{t('pc.menu')}</span></span>
			</a>
			<nav class="flex flex-wrap items-center gap-1 text-sm" aria-label="Main">
				<a class={buttonClass('outline', 'sm')} href="/login">{t('pc.back')}</a>
				{#each locales.filter((l) => l !== data.locale) as l (l)}
					<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(next)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
				{/each}
			</nav>
		</header>
		<main class="mx-auto max-w-7xl px-4 pb-16">
			<PotentialCountries data={data.research} locale={data.locale} />
		</main>
	</div>
{/if}
