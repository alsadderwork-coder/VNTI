<script lang="ts">
	import { buttonClass } from '@vnti/ui/button.svelte';
	import PotentialCountries from '@vnti/ui/potential-countries.svelte';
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
	<div class="relative min-h-screen bg-login-sky">
		<div aria-hidden="true" class="pointer-events-none absolute inset-0 bg-[radial-gradient(60rem_40rem_at_20%_10%,rgb(255_255_255/0.85),transparent_60%),radial-gradient(50rem_35rem_at_90%_90%,rgb(37_99_235/0.18),transparent_60%)]"></div>
		<header class="relative z-10 mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-2 px-4 py-4">
			<a href="/login" class="flex items-center gap-3">
				<span class="flex size-9 items-center justify-center rounded-lg bg-brand-navy text-sm font-bold text-white">V</span>
				<span class="font-semibold tracking-tight text-brand-navy">VNTI <span class="font-normal text-muted-foreground">{t('pc.menu')}</span></span>
			</a>
			<nav class="flex flex-wrap items-center gap-1 text-sm" aria-label="Main">
				<a class={buttonClass('outline', 'sm')} href="/login">{t('pc.back')}</a>
				{#each locales.filter((l) => l !== data.locale) as l (l)}
					<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(next)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
				{/each}
			</nav>
		</header>
		<main class="relative z-10 mx-auto max-w-7xl px-4 pb-16">
			<PotentialCountries data={data.research} locale={data.locale} />
		</main>
	</div>
{/if}
