<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { LayoutList, ArrowRight, Receipt, Paperclip, Repeat, CalendarClock } from '@lucide/svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { ServiceDefinition } from '#lib/services.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	const services = $derived(
		[...new Set(data.products.map((p) => p.productCode))].map((code) => {
			const versions = data.products.filter((p) => p.productCode === code).sort((a, b) => b.versionNumber - a.versionNumber);
			const live = versions.find((v) => v.status === 'Published') ?? null;
			return { code, versions, live, latest: versions[0] };
		})
	);
	const parse = (json: string): Partial<ServiceDefinition> => {
		try {
			return JSON.parse(json);
		} catch {
			return {};
		}
	};
	const fee = (id: string) => data.fees.find((x) => x.versionId === id);
	const variant = (s: string) => (s === 'Published' ? 'success' : s === 'Draft' || s === 'AwaitingApproval' ? 'warning' : 'secondary');
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.services')} subtitle={t('svc.description')} icon={LayoutList}>
		{#snippet actions()}
			<a class={buttonClass('outline', 'sm')} href="/fees"><Receipt class="size-4" />{t('nav.fees')}</a>
		{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if !services.length}<EmptyState icon={LayoutList} title={t('svc.empty')} />{/if}

	<div class="grid gap-4 stagger lg:grid-cols-2">
		{#each services as s (s.code)}
			{@const shown = s.live ?? s.latest}
			{@const def = parse(shown.designJson ?? shown.definitionJson)}
			{@const quote = fee(shown.id)}
			<Card class="grid content-start gap-4 p-4 sm:p-5">
				<div class="flex items-start gap-3">
					<span class="flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><LayoutList class="size-5" /></span>
					<div class="min-w-0 flex-1">
						<div class="flex flex-wrap items-center gap-2">
							<span class="font-semibold">{shown.name}</span>
							<code class="rounded bg-muted px-1.5 text-xs">{s.code}</code>
						</div>
						<p class="line-clamp-2 text-sm text-muted-foreground">{def.content?.summary?.en ?? def.description ?? ''}</p>
					</div>
				</div>
				<dl class="grid grid-cols-2 gap-2 text-sm sm:grid-cols-4">
					<div class="rounded-lg border p-2"><dt class="flex items-center gap-1 text-xs text-muted-foreground"><Receipt class="size-3.5" />{t('svc.fee')}</dt><dd class="font-medium">{quote ? f.money(quote.standard.total, quote.currency) : '-'}</dd></div>
					<div class="rounded-lg border p-2"><dt class="flex items-center gap-1 text-xs text-muted-foreground"><Paperclip class="size-3.5" />{t('svc.tab.documents')}</dt><dd class="font-medium">{def.attachments?.length ?? 0}</dd></div>
					<div class="rounded-lg border p-2"><dt class="flex items-center gap-1 text-xs text-muted-foreground"><Repeat class="size-3.5" />{t('svc.entries')}</dt><dd class="font-medium">{def.maxEntries ? def.maxEntries : t('svc.entries.multiple')}</dd></div>
					<div class="rounded-lg border p-2"><dt class="flex items-center gap-1 text-xs text-muted-foreground"><CalendarClock class="size-3.5" />{t('svc.validity')}</dt><dd class="font-medium">{t('svc.days', { count: def.validityDays ?? 0 })}</dd></div>
				</dl>
				<ol class="grid gap-1.5">
					{#each s.versions.slice(0, 3) as v (v.id)}
						<li class="flex flex-wrap items-center gap-2 rounded-lg border px-3 py-2 text-sm">
							<span class="font-mono text-xs text-muted-foreground">v{v.versionNumber}</span>
							<Badge variant={variant(v.status)}>{status(v.status)}</Badge>
							<span class="order-last w-full text-xs break-words text-muted-foreground sm:order-none sm:w-auto sm:min-w-0 sm:flex-1 sm:truncate">{v.changeNote ?? f.dateTime(v.publishedAt ?? v.createdAt)}</span>
							<a class="{buttonClass('ghost', 'sm')} ms-auto" href={`/services/${v.id}`} aria-label={t('wfl.open')}><ArrowRight class="size-4 rtl:rotate-180" /></a>
						</li>
					{/each}
				</ol>
				<form method="POST" action="?/newVersion" class="flex justify-end">
					<input type="hidden" name="id" value={s.latest.id} />
					<Button size="sm" type="submit">{t('prod.newVersion')}</Button>
				</form>
			</Card>
		{/each}
	</div>
</div>
