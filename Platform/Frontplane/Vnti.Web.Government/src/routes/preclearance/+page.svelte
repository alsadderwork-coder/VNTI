<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { ShieldCheck, ArrowRight, Receipt, Paperclip, Repeat, CalendarClock, Plus, Pencil, Workflow, Luggage } from '@lucide/svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { mainService } from '#lib/preclearance.js';
	import NewServiceDialog from '#lib/products/NewServiceDialog.svelte';
	import type { ServiceDefinition } from '#lib/services.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	const service = $derived(mainService(data.products));
	const shown = $derived(service ? (service.live ?? service.versions[0]) : null);
	const done = $derived([page.url.searchParams.get('done')].find((k) => k && /^(svc|prod\.done)\./.test(k)) ?? null);
	let creating = $state(false);
	$effect(() => {
		if (form && 'creating' in form && form.creating) creating = true;
	});
	const parse = (json: string): Partial<ServiceDefinition> => {
		try {
			return JSON.parse(json);
		} catch {
			return {};
		}
	};
	const def = $derived(shown ? parse(shown.designJson ?? shown.definitionJson) : {});
	const variant = (s: string) => (s === 'Published' ? 'success' : s === 'Draft' || s === 'AwaitingApproval' ? 'warning' : 'secondary');
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.preclearance')} subtitle={t('pcl.description')} icon={ShieldCheck} />
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if done}<Alert>{t(done)}</Alert>{/if}

	{#if !service || !shown}
		<EmptyState icon={ShieldCheck} title={t('pcl.none')} description={t('pcl.noneHelp')}>
			<Button size="sm" onclick={() => (creating = true)}><Plus class="size-4" />{t('pcl.setUp')}</Button>
		</EmptyState>
		<NewServiceDialog bind:open={creating} products={data.products} {t} />
	{:else}
		<Card class="grid content-start gap-4 p-4 sm:p-4">
			<div class="flex flex-wrap items-start gap-3">
				<span class="flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><ShieldCheck class="size-5" /></span>
				<div class="min-w-0 flex-1">
					<div class="flex flex-wrap items-center gap-2">
						<span class="font-semibold">{shown.name}</span>
						<code class="rounded bg-muted px-1.5 text-xs">{service.code}</code>
						<Badge variant={variant(shown.status)}>{status(shown.status)} v{shown.versionNumber}</Badge>
					</div>
					<p class="line-clamp-2 text-sm text-muted-foreground">{def.content?.summary?.en ?? def.description ?? ''}</p>
				</div>
				<div class="flex flex-wrap gap-2">
					{#if service.pending[0]}
						<a class={buttonClass('default', 'sm')} href={`/preclearance/${service.pending[0].id}`}><Pencil class="size-4" />{t('pcl.openDraft', { n: service.pending[0].versionNumber })}</a>
					{:else}
						<form method="POST" action="?/newVersion"><input type="hidden" name="id" value={service.versions[0].id} /><Button size="sm" type="submit"><Pencil class="size-4" />{t('pcl.change')}</Button></form>
					{/if}
					<a class={buttonClass('outline', 'sm')} href={`/workflows/${shown.id}`}><Workflow class="size-4" />{t('pcl.workflow')}</a>
					<a class={buttonClass('outline', 'sm')} href={`/workflows/${shown.id}?tab=trip`}><Luggage class="size-4" />{t('pcl.tripWorkflow')}</a>
				</div>
			</div>
			<dl class="grid grid-cols-2 gap-2 text-sm sm:grid-cols-4">
				<div class="rounded-lg border p-2"><dt class="flex items-center gap-1 text-xs text-muted-foreground"><Receipt class="size-3.5" />{t('svc.tab.entryFees')}</dt><dd class="font-medium">{def.entryTypes?.length ?? 0}</dd></div>
				<div class="rounded-lg border p-2"><dt class="flex items-center gap-1 text-xs text-muted-foreground"><Paperclip class="size-3.5" />{t('svc.tab.documents')}</dt><dd class="font-medium">{def.attachments?.length ?? 0}</dd></div>
				<div class="rounded-lg border p-2"><dt class="flex items-center gap-1 text-xs text-muted-foreground"><Repeat class="size-3.5" />{t('svc.entries')}</dt><dd class="font-medium">{def.maxEntries ? def.maxEntries : t('svc.entries.multiple')}</dd></div>
				<div class="rounded-lg border p-2"><dt class="flex items-center gap-1 text-xs text-muted-foreground"><CalendarClock class="size-3.5" />{t('svc.validity')}</dt><dd class="font-medium">{t('svc.days', { count: def.validityDays ?? 0 })}</dd></div>
			</dl>
			<div class="grid gap-1.5">
				<div class="text-sm font-medium">{t('pcl.versions')}</div>
				<ol class="grid gap-1.5">
					{#each service.versions as v (v.id)}
						<li class="flex flex-wrap items-center gap-2 rounded-lg border px-3 py-2 text-sm">
							<span class="font-mono text-xs text-muted-foreground">v{v.versionNumber}</span>
							<Badge variant={variant(v.status)}>{status(v.status)}</Badge>
							<span class="order-last w-full text-xs break-words text-muted-foreground sm:order-none sm:w-auto sm:min-w-0 sm:flex-1 sm:truncate">{v.changeNote ?? f.dateTime(v.publishedAt ?? v.createdAt)}</span>
							<a class="{buttonClass('ghost', 'sm')} ms-auto" href={`/preclearance/${v.id}`} aria-label={t('wfl.open')}><ArrowRight class="size-4 rtl:rotate-180" /></a>
						</li>
					{/each}
				</ol>
			</div>
		</Card>
		{#if service.others.length}
			<Alert title={t('pcl.others')}>
				<p class="text-sm">{t('pcl.othersHelp')}</p>
				<ul class="mt-1 flex flex-wrap gap-2 text-sm">
					{#each service.others as o (o.code)}<li><a class="underline" href={`/preclearance/${o.latest.id}`}><code>{o.code}</code></a></li>{/each}
				</ul>
			</Alert>
		{/if}
	{/if}
</div>
