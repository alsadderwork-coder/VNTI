<script lang="ts">
	import Button from '@vnti/ui/button.svelte';
	import { selectClass } from '@vnti/ui/select.svelte';
	import { countryName } from '@vnti/ui/i18n';
	import DestinationMap from '@vnti/ui/destination-map.svelte';
	import { ArrowUpRight } from '@lucide/svelte';
	import { byDestination } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, n, country, locale } = $derived(i18n(data.locale));
	const destinations = $derived(byDestination(data.catalogue, country, locale));
	const name = $derived(countryName(data.locale));
	// ADR-051 decision 1: the first step is always choosing a nationality.
	const steps = ['nationality', 'profile', 'apply', 'decide'] as const;
</script>

<section class={['brand-panel grid items-center gap-7 rounded-panel px-5 pt-8 sm:px-10 sm:pt-12 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.12fr)] lg:gap-8 lg:ps-13', destinations.length ? 'pb-21 sm:pb-33' : 'pb-8 sm:pb-12']}>
	<div>
		<h1 class="text-[2.125rem] leading-[1.2] font-medium tracking-tight text-balance whitespace-pre-line sm:text-5xl rtl:leading-[1.45]">{t('home.title')}</h1>
		<p class="mt-5 max-w-[31em] text-pretty text-muted-foreground sm:text-[1.0625rem]">{t('home.lead')}</p>
		<form method="GET" action="/start" class="mt-7 max-w-md rounded-xl border bg-card p-4 sm:p-5">
			<label for="citizen" class="text-base font-semibold">{t('start.title')}</label>
			<p class="mt-1 text-sm text-pretty text-muted-foreground">{t('home.start.lead')}</p>
			<div class="mt-3 flex flex-col gap-2.5 sm:flex-row">
				<select id="citizen" name="citizen" required class={selectClass}>
					<option value="" disabled selected>{t('home.start.placeholder')}</option>
					{#each data.members as m (m.country)}
						<option value={m.country}>{name(m.country)}</option>
					{/each}
					<option value="other">{t('start.other')}</option>
				</select>
				<Button type="submit" class="shrink-0">{t('home.start.continue')}</Button>
			</div>
		</form>
		<p class="mt-4 text-sm"><a href="/services" class="underline underline-offset-4">{t('home.services')}</a></p>
	</div>
	<DestinationMap countries={destinations} origin={{ title: t('home.profile'), detail: t('home.profileVerified') }} />
</section>

{#if destinations.length}
	<section aria-label={t('nav.services')} class="relative -mt-14 grid gap-2.5 px-3 sm:-mt-23 sm:grid-cols-[repeat(auto-fit,minmax(15rem,1fr))] sm:gap-4 sm:px-7">
		{#each destinations as d (d.code)}
			<a href={`/services#${d.code}`} class="group flex flex-col justify-between gap-5 rounded-xl border bg-card p-4.5 transition-colors hover:border-primary/50 sm:min-h-44 sm:p-6">
				<div>
					<h2 class="text-[1.375rem] leading-tight font-semibold tracking-tight">{d.name}</h2>
					<p class="mt-1 text-[0.9375rem] text-muted-foreground">{n('svc.count', d.services.length)}</p>
				</div>
				<div class="flex items-end justify-between gap-3 font-medium">
					{t('svc.from', { amount: f.money(d.from.amount, d.from.currency) })}
					<ArrowUpRight class="size-6 shrink-0 text-primary rtl:-scale-x-100" />
				</div>
			</a>
		{/each}
	</section>
{/if}

<section class="px-2 pt-11 sm:px-7 sm:pt-18">
	<h2 class="text-2xl font-medium tracking-tight sm:text-3xl">{t('home.how')}</h2>
	<ol class="mt-7 grid gap-6 md:grid-cols-2 md:gap-10 xl:grid-cols-4">
		{#each steps as step, i (step)}
			<li class="border-t-2 border-panel pt-4 dark:border-primary">
				<span class="font-semibold text-primary">{i + 1}</span>
				<h3 class="mt-1 text-lg leading-snug font-semibold">{t(`home.how.${step}`)}</h3>
				<p class="mt-1 text-pretty text-muted-foreground">{t(`home.how.${step}.text`)}</p>
			</li>
		{/each}
	</ol>
</section>

<section class="mt-10 grid items-center gap-x-8 gap-y-2.5 rounded-xl bg-info-subtle p-5.5 sm:mx-7 sm:mt-16 sm:p-8 md:grid-cols-2">
	<h2 class="text-xl font-medium tracking-tight sm:text-2xl">{t('home.control')}</h2>
	<p class="text-pretty">{t('home.control.text')}</p>
</section>
