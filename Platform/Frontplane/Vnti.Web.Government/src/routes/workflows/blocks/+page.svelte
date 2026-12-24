<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import { Boxes, Plus, ArrowRight } from '@lucide/svelte';
	import DefaultFlowBar from '#lib/designer/DefaultFlowBar.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	let open = $state(false);
	const codes = $derived([...new Set(data.blocks.map((b) => b.code))]);
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.blocks')} subtitle={t('blk.description')} icon={Boxes}>
		{#snippet actions()}<Button size="sm" onclick={() => (open = true)}><Plus class="size-4" />{t('blk.new')}</Button>{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if !codes.length}<EmptyState icon={Boxes} title={t('blk.empty')} description={t('blk.emptyHelp')} />{/if}
	<div class="grid gap-4 stagger md:grid-cols-2 xl:grid-cols-3">
		{#each codes as code (code)}
			{@const versions = data.blocks.filter((b) => b.code === code).sort((a, b) => b.versionNumber - a.versionNumber)}
			{@const latest = versions[0]}
			{@const published = versions.find((v) => v.status === 'Published')}
			<Card class="grid gap-3 p-4 sm:p-4">
				<div class="flex flex-wrap items-center gap-2">
					<span class="font-semibold">{latest.name}</span>
					<code class="rounded bg-muted px-1.5 text-xs">{code}</code>
				</div>
				{#if latest.description}<p class="text-sm text-muted-foreground">{latest.description}</p>{/if}
				<DefaultFlowBar steps={(published ?? latest).steps} catalogue={data.catalogue} locale={page.data.locale} {t} />
				<span class="text-xs text-muted-foreground">{t('blk.stepCount', { count: (published ?? latest).steps.length })}</span>
				<div class="grid gap-1.5">
					{#each versions.slice(0, 3) as v (v.id)}
						<a href={`/workflows/blocks/${v.id}`} class="flex items-center min-h-10 gap-2 rounded-lg border px-3 py-1.5 text-sm transition-colors hover:border-primary/50 hover:bg-muted">
							<span class="font-mono text-xs">v{v.versionNumber}</span>
							<Badge variant={v.status === 'Published' ? 'success' : v.status === 'Retired' ? 'secondary' : 'warning'}>{status(v.status)}</Badge>
							<span class="truncate text-xs text-muted-foreground">{v.changeNote ?? f.dateTime(v.createdAt)}</span>
							<ArrowRight class="ms-auto size-3.5 rtl:rotate-180" />
						</a>
					{/each}
				</div>
				{#if published && latest.status === 'Published'}
					<form method="POST" action="?/create" class="mt-auto flex sm:justify-end"><input type="hidden" name="from" value={published.id} /><Button size="sm" variant="outline" type="submit">{t('prod.newVersion')}</Button></form>
				{/if}
			</Card>
		{/each}
	</div>
</div>

<Dialog bind:open title={t('blk.new')} description={t('blk.newHelp')}>
	<form method="POST" action="?/create" class="grid gap-4">
		<Label>{t('blk.code')}<Input name="code" required pattern="[a-z0-9\-]{'{'}2,40{'}'}" value={form?.code ?? ''} placeholder="registry-check" /></Label>
		<Label>{t('case.name')}<Input name="name" required value={form?.name ?? ''} /></Label>
		<Button type="submit">{t('blk.create')}</Button>
	</form>
</Dialog>
