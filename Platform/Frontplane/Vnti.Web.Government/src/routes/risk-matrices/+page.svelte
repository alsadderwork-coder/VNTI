<script lang="ts">
	import { Gauge, Plus, ArrowUpRight } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	const locale = $derived(page.data.locale as 'en' | 'ar');
	const codes = $derived([...new Set(data.library.versions.map((v) => v.code))]);
	const nameOf = (n: Record<string, string>) => n[locale] || n.en || Object.values(n)[0] || '';
	const tone = (s: string) => (s === 'Published' ? 'default' : s === 'AwaitingApproval' ? 'secondary' : 'outline');
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.riskMatrices')} subtitle={t('rml.subtitle')} icon={Gauge}>
		{#snippet actions()}<Button size="sm" href="/risk-matrices/new"><Plus class="size-4" />{t('rml.new')}</Button>{/snippet}
	</PageHeader>

	<Card class="flex flex-wrap items-center gap-3 p-4">
		<div class="grid gap-1">
			<div class="flex items-center gap-2 font-semibold">{t('rml.default')}<code class="text-xs text-muted-foreground" dir="ltr">DEFAULT</code></div>
			<p class="text-sm text-muted-foreground">{t('rml.defaultHelp')}</p>
		</div>
		{#if data.canDefault}<a href="/risk-matrix" class="ms-auto inline-flex items-center gap-1 text-sm text-primary hover:underline">{t('rml.openDefault')}<ArrowUpRight class="size-3.5" /></a>{/if}
	</Card>

	{#if codes.length}
		<div class="grid gap-4 stagger md:grid-cols-2 xl:grid-cols-3">
			{#each codes as code (code)}
				{@const versions = data.library.versions.filter((v) => v.code === code).sort((x, y) => y.versionNumber - x.versionNumber)}
				{@const latest = versions[0]}
				{@const live = versions.find((v) => v.status === 'Published')}
				<Card class="relative grid gap-3 p-4 transition-colors hover:border-primary/50 sm:p-4">
					<div class="flex items-start gap-3">
						<span class="grid size-9 shrink-0 place-items-center rounded-lg bg-primary/10 text-primary"><Gauge class="size-4.5" /></span>
						<div class="min-w-0">
							<a href={`/risk-matrices/${latest.id}`} class="font-semibold after:absolute after:inset-0 after:rounded-[inherit] hover:underline">{nameOf(latest.body.name)}</a>
							<code class="text-xs text-muted-foreground" dir="ltr">{code}</code>
						</div>
						<Badge variant={tone(latest.status)} class="ms-auto">{t(`status.${latest.status}`)}</Badge>
					</div>
					{#if latest.body.description}<p class="text-sm text-muted-foreground">{latest.body.description}</p>{/if}
					<div class="flex flex-wrap gap-2 text-xs text-muted-foreground">
						<span>{t('rml.criteria', { count: latest.body.matrix.criteria?.length ?? 0 })}</span>
						<span>·</span>
						<span>{latest.body.matrix.size ?? 5} × {latest.body.matrix.size ?? 5}</span>
						{#if live}<span>·</span><span>{t('rml.live', { version: live.versionNumber })}</span>{/if}
					</div>
					<div class="relative z-10 flex flex-wrap gap-1.5">
						{#each versions as v (v.id)}
							<a href={`/risk-matrices/${v.id}`} class="rounded-md border px-2 py-0.5 text-xs hover:bg-muted">v{v.versionNumber} · {t(`status.${v.status}`)}{v.publishedAt ? ` · ${f.date(v.publishedAt)}` : ''}</a>
						{/each}
					</div>
				</Card>
			{/each}
		</div>
	{:else}
		<EmptyState icon={Gauge} title={t('rml.empty')} description={t('rml.emptyHelp')} />
	{/if}
</div>
