<script lang="ts">
	import { FolderOpen } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import DocumentViewer from '@vnti/ui/document-viewer.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import Field from './Field.svelte';
	import More from './More.svelte';
	import Row from './Row.svelte';

	let { d, fileOf, class: className }: { d: CaseDetail; fileOf: (id: string) => string; class?: string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const files = $derived(d.attachments ?? []);
	const withheld = $derived(d.package?.withheldAttachments ?? []);
	const fin = $derived(d.package?.financial);
	const amount = (value: number) => (fin?.currency ? fmt.money(value, fin.currency) : fmt.number(value));
</script>

<CaseCard id="files" icon={FolderOpen} title={t('case.files')} description={t('case.attachments.description')} class={className}>
	{#if files.length || withheld.length}
		<ul class="grid gap-x-6 @2xl:grid-cols-2 @2xl:[&>li:nth-child(2)]:border-t-0">
			{#each files as a (a.id)}
				<Row title={a.label ?? a.requirementCode} note={`${a.fileName}, ${Math.max(1, Math.round(a.sizeBytes / 1024))} KB`}>
					{#if a.available}<DocumentViewer href={fileOf(a.id)} name={a.fileName} mediaType={a.mediaType} {t} />{:else}<span class="text-xs text-muted-foreground">{t('case.attachments.removed')}</span>{/if}
				</Row>
			{/each}
			<!-- ADR-063 (walkthrough item 12): types this country asks for that the traveller's hosting country does not send here. -->
			{#each withheld as w (w)}<Row title={w} note={t('case.files.withheldHelp')}><Badge variant="warning">{t('case.files.withheld')}</Badge></Row>{/each}
		</ul>
	{/if}
	{#if fin}
		<div class={['grid gap-3', (files.length || withheld.length) && 'border-t pt-3']}>
			<div><h3 class="text-xs font-semibold text-muted-foreground">{t('case.financial')}</h3><p class="text-xs text-muted-foreground">{fin.method === 'open-banking' ? t('case.financial.bank') : t('case.financial.document')}</p></div>
			<dl class="grid grid-cols-[repeat(auto-fill,minmax(min(100%,11rem),1fr))] gap-x-4 gap-y-3">
				{#if fin.documentClass}<Field label={t('case.document')}>{status(fin.documentClass)}</Field>{/if}
				{#if fin.periodStart}<Field label={t('case.financial.period')}>{t('common.range', { from: fmt.date(fin.periodStart), to: fmt.date(fin.periodEnd) })}</Field>{/if}
				{#if fin.averageBalance !== null}<Field label={t('case.financial.average')}>{amount(fin.averageBalance)}</Field>{/if}
				{#if fin.minimumBalance !== null}<Field label={t('case.financial.minimum')}>{amount(fin.minimumBalance)}</Field>{/if}
				{#if fin.closingBalance !== null}<Field label={t('case.financial.closing')}>{amount(fin.closingBalance)}</Field>{/if}
				{#if fin.recurringIncome !== null}<Field label={t('case.financial.income')}>{fin.recurringIncome ? t('case.financial.incomeYes', { amount: fin.monthlyIncome === null ? '' : amount(fin.monthlyIncome) }) : t('case.financial.incomeNo')}</Field>{/if}
				{#if fin.minFieldConfidence !== null}<Field label={t('case.financial.confidence')}>{fin.minFieldConfidence}</Field>{/if}
				{#if fin.issues}<Field label={t('case.financial.issues')}>{fin.issues.length === 0 ? t('common.none') : fin.issues.join(', ')}</Field>{/if}
			</dl>
		</div>
	{/if}
	{#if files.length}
		<More label={t('case.files.fingerprints')}>
			{#each files as a (a.id)}<div><div>{a.fileName}, {fmt.dateTime(a.receivedAt)}</div><code class="break-all" dir="ltr">SHA-256 {a.sha256}</code></div>{/each}
		</More>
	{/if}
</CaseCard>
