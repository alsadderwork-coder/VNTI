<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { LayoutList, ArrowUpRight } from '@lucide/svelte';
	import { byDestination, text, indicativeTotal, serviceKey } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, n, country, locale } = $derived(i18n(data.locale));
	const destinations = $derived(byDestination(data.catalogue, country, locale));
</script>

<div class="grid gap-5 sm:gap-6">
	<PageHeader title={t('svc.title')} subtitle={t('svc.lead')} icon={LayoutList} />
	{#if !data.catalogue.length}<EmptyState icon={LayoutList} title={t('apply.noProducts')} />{/if}
	{#each destinations as d (d.code)}
		<section id={d.code} aria-labelledby={`${d.code}-name`} class="grid scroll-mt-20 gap-x-8 gap-y-3 sm:px-2 lg:grid-cols-[13rem_minmax(0,1fr)]">
			<div class="px-1">
				<h2 id={`${d.code}-name`} class="text-2xl leading-tight font-medium tracking-tight">{d.name}</h2>
				<p class="text-muted-foreground">{n('svc.count', d.services.length)}</p>
			</div>
			<ul class="divide-y overflow-hidden rounded-xl border bg-card">
				{#each d.services as item (serviceKey(item))}
					<li>
						<a href={`/services/${item.destination}/${item.productCode}`} class="flex flex-col gap-3 p-4 transition-colors hover:bg-muted sm:flex-row sm:justify-between sm:gap-4 sm:px-6 sm:py-5">
							<div class="min-w-0">
								<h3 class="text-[1.0625rem] leading-snug font-semibold">{item.name}</h3>
								<p class="mt-1 line-clamp-2 max-w-[38em] text-[0.9375rem] text-muted-foreground">{text(item.publication.content?.summary, locale, item.publication.defaultLanguage) || item.publication.description}</p>
								<p class="mt-2.5 flex flex-wrap gap-x-4.5 gap-y-1 text-sm font-medium">
									<span>{item.publication.maxEntries ? n('svc.entries.count', item.publication.maxEntries) : t('svc.entries.multiple')}</span>
									<span>{t('apply.validDays', { days: item.publication.validityDays })}</span>
									{#if item.publication.attachments?.length}<span>{n('svc.documentsCount', item.publication.attachments.length)}</span>{/if}
								</p>
							</div>
							<div class="flex items-center justify-between gap-3.5 font-semibold whitespace-nowrap">
								{#if indicativeTotal(item, false) > 0}{t('svc.from', { amount: f.money(indicativeTotal(item, false), item.publication.currency) })}{:else}<span class="text-sm font-medium text-muted-foreground">{t('svc.noFee')}</span>{/if}
								<ArrowUpRight class="size-5.5 shrink-0 text-primary rtl:-scale-x-100" />
							</div>
						</a>
					</li>
				{/each}
			</ul>
		</section>
	{/each}
</div>
