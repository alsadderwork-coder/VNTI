<!-- ADR-088 (Ahmad 29 December 2026): the applications only; what each country decides opens on the application's page. -->
<script lang="ts">
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import { ChevronRight, CircleAlert, CircleCheck, FileText, IdCard, Plus } from '@lucide/svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { invalidateAll } from '$app/navigation';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import { approvalChanges, approvalText, countriesOf, moving, subVariant, waitingOf } from '#lib/applications.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, country, f, status } = $derived(i18n(data.locale));
	const lines = $derived(data.submissions.flatMap((s) => s.applications));
	const anyGranted = $derived(lines.some((d) => d.status === 'Granted'));
	const pending = $derived(lines.some((d) => moving.has(d.status)));
	// The open one first, then the newest.
	const listed = $derived([...data.submissions].sort((a, b) => Number(!!b.open) - Number(!!a.open) || b.createdAt.localeCompare(a.createdAt)));
	let walletReset = $state(false);

	// Applications move on the destination's side; refresh while any is in progress.
	$effect(() => {
		if (!pending) return;
		const timer = setInterval(() => invalidateAll(), 5000);
		return () => clearInterval(timer);
	});
</script>

<div class="grid gap-4">
	<PageHeader title={t('applications.title')} subtitle={t('applications.lead')} icon={FileText}>
		{#snippet actions()}{#if !data.openId && listed.length}<Button href="/application"><Plus />{t('applications.new')}</Button>{/if}{/snippet}
	</PageHeader>

	{#if form && 'error' in form && form.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if data.discarded}<Alert>{t('applications.draft.discarded')}</Alert>{/if}
	{#if form && 'walletReset' in form}<Alert>{t('applications.walletReset.done')}</Alert>{/if}

	{#each listed as sub (sub.id)}
		{@const waiting = waitingOf(sub)}
		<div class="rounded-[1.5rem] border bg-card shadow-soft transition-colors hover:border-primary/40">
			<a href={`/applications/${sub.id}`} class="grid gap-3 rounded-[1.5rem] p-4 text-sm focus-visible:ring-[3px] focus-visible:ring-ring/50 focus-visible:outline-none sm:p-5">
				<span class="flex items-center gap-3">
					<span class="grid min-w-0 flex-1 gap-1">
						<span class="flex flex-wrap items-center gap-2">
							<span class="text-base font-semibold">{t('applications.of', { when: f.date(sub.createdAt) })}</span>
							{#if sub.subStatus}<Badge variant={subVariant(sub.subStatus) as never}>{t(`status.sub.${sub.subStatus}`)}</Badge>{:else}<Badge variant={statusVariant(sub.status) as never}>{status(sub.status)}</Badge>{/if}
						</span>
						<span class="text-muted-foreground">{countriesOf(sub).map(country).join(data.locale === 'ar' ? '، ' : ', ')}</span>
					</span>
					<ChevronRight class="size-5 shrink-0 text-muted-foreground rtl:rotate-180" aria-hidden="true" />
				</span>
				{#each approvalChanges(sub) as change (change.line.id)}
					<span class={['flex items-start gap-2 rounded-lg border p-3', change.kind === 'reinstated' ? 'border-success/40 bg-success/5' : 'border-destructive/40 bg-destructive/5']}>
						{#if change.kind === 'reinstated'}<CircleCheck class="mt-0.5 size-4 shrink-0 text-success" aria-hidden="true" />{:else}<CircleAlert class="mt-0.5 size-4 shrink-0 text-destructive" aria-hidden="true" />{/if}{approvalText(change, t, country, f.date)}
					</span>
				{/each}
				{#if waiting.length}
					<span class="grid gap-1 rounded-lg border border-warning/40 bg-warning/10 p-3">
						{#each waiting as w (`${w.kind}:${w.line.id}`)}
							<span class="flex items-center gap-2 font-medium"><CircleAlert class="size-4 shrink-0" aria-hidden="true" />{t(`applications.waiting.${w.kind}`, { country: country(w.line.destination) })}</span>
						{/each}
					</span>
				{/if}
			</a>
			{#if sub.id === data.openId && data.more}
				<div class="border-t px-4 py-3 text-sm sm:px-5">
					{#if data.more === 'add'}<Button href="/apply" variant="outline" size="sm"><Plus />{t('applications.addCountry')}</Button>{:else}<p class="text-muted-foreground">{t('applications.allCountries')}</p>{/if}
				</div>
			{/if}
		</div>
	{:else}
		<EmptyState icon={FileText} title={t('applications.none')}><Button href="/application">{t('applications.new')}</Button></EmptyState>
	{/each}
	{#if listed.length}<p class="text-xs text-muted-foreground">{t('applications.oneRule')}</p>{/if}

	{#if anyGranted}
		<div class="flex flex-wrap items-center justify-between gap-3 rounded-xl border bg-card p-4 text-sm">
			<Button href="/card" variant="outline" size="sm"><IdCard />{t('applications.card')}</Button>
			<Button type="button" variant="ghost" size="sm" onclick={() => (walletReset = true)}>{t('applications.walletReset.title')}</Button>
		</div>
	{/if}

	<FormDialog bind:open={walletReset} title={t('applications.walletReset.title')} description={t('applications.walletReset.body')} action="?/walletReset" submitLabel={t('applications.walletReset.button')} cancelLabel={t('ui.cancel')} variant="destructive" />
</div>
