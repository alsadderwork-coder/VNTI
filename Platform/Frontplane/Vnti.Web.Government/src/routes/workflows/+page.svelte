<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Workflow, Boxes, History, ArrowRight, GitBranch } from '@lucide/svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	// One card per product, newest version first, like AMAN's workflow list.
	const products = $derived(
		[...new Set(data.products.map((p) => p.productCode))].map((code) => ({
			code,
			versions: data.products.filter((p) => p.productCode === code).sort((a, b) => b.versionNumber - a.versionNumber)
		}))
	);
	const steps = (json: string) => {
		try {
			return (JSON.parse(json).workflow?.steps ?? []).length as number;
		} catch {
			return 0;
		}
	};
	const variant = (s: string) => (s === 'Published' ? 'success' : s === 'Draft' || s === 'AwaitingApproval' ? 'warning' : 'secondary');
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.workflows')} subtitle={t('wfl.description')} icon={Workflow}>
		{#snippet actions()}
			<a class={buttonClass('outline', 'sm')} href="/workflows/blocks"><Boxes class="size-4" />{t('nav.blocks')}</a>
			<a class={buttonClass('outline', 'sm')} href="/workflows/runs"><History class="size-4" />{t('nav.runs')}</a>
		{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}

	{#if !products.length}
		<EmptyState icon={Workflow} title={t('wfl.empty')} />
	{/if}
	<div class="grid gap-4 stagger lg:grid-cols-2">
		{#each products as product (product.code)}
			{@const latest = product.versions[0]}
			<Card class="grid gap-4 p-5 transition hover:shadow-lift">
				<div class="flex items-start gap-3">
					<span class="brand-gradient flex size-10 shrink-0 items-center justify-center rounded-xl text-white"><GitBranch class="size-5" /></span>
					<div class="min-w-0 flex-1">
						<div class="flex flex-wrap items-center gap-2">
							<span class="font-semibold">{latest.name}</span>
							<code class="rounded bg-muted px-1.5 text-xs">{product.code}</code>
						</div>
						<p class="text-xs text-muted-foreground">{t('wfl.versions', { count: product.versions.length })}</p>
					</div>
				</div>
				<ol class="grid gap-1.5">
					{#each product.versions.slice(0, 4) as v (v.id)}
						<li class="flex items-center gap-2 rounded-lg border px-3 py-2 text-sm">
							<span class="font-mono text-xs text-muted-foreground">v{v.versionNumber}</span>
							<Badge variant={variant(v.status)}>{status(v.status)}</Badge>
							<span class="truncate text-xs text-muted-foreground">{v.changeNote ?? f.dateTime(v.publishedAt ?? v.createdAt)}</span>
							<span class="ms-auto text-xs text-muted-foreground">{t('wfl.steps', { count: steps(v.designJson ?? v.definitionJson) })}</span>
							<a class={buttonClass('ghost', 'sm')} href={`/workflows/${v.id}`} aria-label={t('wfl.open')}><ArrowRight class="size-4 rtl:rotate-180" /></a>
						</li>
					{/each}
				</ol>
				<form method="POST" action="?/newVersion" class="flex justify-end">
					<input type="hidden" name="id" value={latest.id} />
					<Button size="sm" type="submit">{t('prod.newVersion')}</Button>
				</form>
			</Card>
		{/each}
	</div>
</div>
