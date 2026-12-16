<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { LayoutList, ArrowRight, Paperclip } from '@lucide/svelte';
	import { text, indicativeTotal, serviceKey } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, locale } = $derived(i18n(data.locale));
	const destinations = $derived([...new Set(data.catalogue.map((c) => c.destination))].sort());
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('svc.title')}</h1>
		<p class="text-sm text-muted-foreground">{t('svc.lead')}</p>
	</div>
	{#if !data.catalogue.length}<EmptyState icon={LayoutList} title={t('apply.noProducts')} />{/if}
	{#each destinations as d (d)}
		<section class="grid gap-3">
			<h2 class="text-lg font-semibold">{d}</h2>
			<div class="grid gap-3 stagger md:grid-cols-2">
				{#each data.catalogue.filter((c) => c.destination === d) as item (serviceKey(item))}
					<a href={`/services/${item.destination}/${item.productCode}`} class="group">
						<Card class="grid h-full gap-3 p-5 transition group-hover:shadow-lift">
							<div class="flex items-start gap-2">
								<div class="flex-1">
									<div class="font-semibold">{item.name}</div>
									<p class="line-clamp-2 text-sm text-muted-foreground">{text(item.publication.content?.summary, locale, item.publication.defaultLanguage) || item.publication.description}</p>
								</div>
								<ArrowRight class="size-4 text-muted-foreground transition group-hover:translate-x-0.5 rtl:rotate-180" />
							</div>
							<div class="flex flex-wrap gap-2">
								<Badge variant="outline">{t('svc.from', { amount: f.money(indicativeTotal(item, false), item.publication.currency) })}</Badge>
								<Badge variant="outline">{item.publication.maxEntries ? t('svc.entries.count', { count: item.publication.maxEntries }) : t('svc.entries.multiple')}</Badge>
								<Badge variant="outline">{t('apply.validDays', { days: item.publication.validityDays })}</Badge>
								{#if item.publication.attachments?.length}<Badge variant="secondary"><Paperclip class="size-3" />{t('svc.documentsCount', { count: item.publication.attachments.length })}</Badge>{/if}
							</div>
						</Card>
					</a>
				{/each}
			</div>
		</section>
	{/each}
</div>
