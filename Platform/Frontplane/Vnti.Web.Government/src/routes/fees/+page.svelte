<script lang="ts">
	import CodeChip from '@vnti/ui/code-chip.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { buttonClass } from '@vnti/ui/button.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Receipt, LayoutList, Pencil } from '@lucide/svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { pick } from '#lib/services.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, status, locale } = $derived(i18n(page.data.locale));
	let showAll = $state(false);
	// By default the live version of each service, and any draft or version awaiting approval.
	const rows = $derived(showAll ? data.fees : data.fees.filter((x) => x.status === 'Published' || x.status === 'Draft' || x.status === 'AwaitingApproval'));
	const variant = (s: string) => (s === 'Published' ? 'success' : s === 'Draft' || s === 'AwaitingApproval' ? 'warning' : 'secondary');
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.fees')} subtitle={t('fees.description')} icon={Receipt}>
		{#snippet actions()}
			<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={showAll} />{t('fees.showAll')}</label>
			<a class={buttonClass('outline', 'sm')} href="/services"><LayoutList class="size-4" />{t('nav.services')}</a>
		{/snippet}
	</PageHeader>
	{#if !rows.length}<EmptyState icon={Receipt} title={t('svc.empty')} />{/if}
	<div class="grid gap-4 stagger xl:grid-cols-2">
		{#each rows as b (b.versionId)}
			<Card class="grid content-start gap-4 p-4 sm:p-5">
				<div class="flex items-start gap-2">
					<div class="flex min-w-0 flex-1 flex-wrap items-center gap-2">
					<span class="font-semibold">{b.name}</span>
					<CodeChip value={b.productCode} copyLabel={t('ic.copy')} />
					<span class="font-mono text-xs text-muted-foreground">v{b.versionNumber}</span>
					<Badge variant={variant(b.status)}>{status(b.status)}</Badge>
					</div>
					<a class="{buttonClass('ghost', 'sm')} shrink-0" href={`/services/${b.versionId}`} aria-label={t('wfl.open')}><Pencil class="size-4" /></a>
				</div>
				<Table columns={[t('fees.line'), t('fees.when'), { label: t('fees.tax'), end: true }, { label: t('svc.fees.amount'), end: true }]}>
						{#each b.lines as l (l.code)}
							<tr>
								<td>
									<div>{l.labels?.[locale] || l.label}</div>
									{#if pick(l.description, locale)}<div class="text-xs font-normal text-muted-foreground">{pick(l.description, locale)}</div>{/if}
									{#if l.exemptNationalities.length}<div class="text-xs font-normal text-muted-foreground">{t('svc.fees.exemptShort', { list: l.exemptNationalities.join(', ') })}</div>{/if}
									{#if l.accountCode}<div class="font-mono text-[11px] text-muted-foreground">{l.accountCode}</div>{/if}
								</td>
								<td class="text-xs">{l.appliesWhen === 'expedited' ? t('svc.fees.expedited') : t('svc.fees.always')}</td>
								<td class="end text-xs">{l.taxRatePercent ? `${l.taxRatePercent}% · ${f.money(l.taxIncluded, b.currency)}` : '-'}</td>
								<td class="end font-mono">{f.money(l.amount, b.currency)}</td>
							</tr>
						{/each}
						{#if b.platformLine}
							<tr class="text-muted-foreground">
								<td>{b.platformLine.label} <Badge variant="info">{t('svc.fees.platform')}</Badge></td>
								<td class="text-xs">{t('svc.fees.always')}{#if b.platformExpeditedAmount !== null}, {t('svc.fees.expedited')}: {f.money(b.platformExpeditedAmount, b.currency)}{/if}</td>
								<td class="end text-xs">-</td>
								<td class="end font-mono">{f.money(b.platformLine.amount, b.currency)}</td>
							</tr>
						{:else if b.platformNotApplied}
							<tr><td colspan="4" class="text-xs text-muted-foreground">{t('svc.fees.platformNot', { reason: b.platformNotApplied })}</td></tr>
						{/if}
				</Table>
				<div class="grid grid-cols-2 gap-2 text-sm">
					<div class="rounded-lg bg-muted/50 p-3"><div class="text-xs text-muted-foreground">{t('svc.fees.standardTotal')}</div><div class="text-lg font-semibold">{f.money(b.standard.total, b.currency)}</div></div>
					<div class="rounded-lg bg-muted/50 p-3"><div class="text-xs text-muted-foreground">{t('svc.fees.expeditedTotal')}</div><div class="text-lg font-semibold">{b.expedited ? f.money(b.expedited.total, b.currency) : t('fees.noExpedite')}</div></div>
				</div>
				<div class="text-xs text-muted-foreground">
					{b.maxEntries ? t('svc.entries.count', { count: b.maxEntries }) : t('svc.entries.multiple')} · {t('svc.validity')}: {t('svc.days', { count: b.validityDays })} · {t('svc.maxStay')}: {t('svc.days', { count: b.maxStayDays })}
				</div>
			</Card>
		{/each}
	</div>
</div>
