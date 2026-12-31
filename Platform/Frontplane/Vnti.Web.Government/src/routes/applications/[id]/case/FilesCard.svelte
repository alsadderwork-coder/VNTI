<script lang="ts">
	import { FolderOpen } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import DocumentViewer from '@vnti/ui/document-viewer.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import Field from './Field.svelte';
	import FilePicture from './FilePicture.svelte';
	import Row from './Row.svelte';

	let { d, fileOf, class: className }: { d: CaseDetail; fileOf: (id: string) => string; class?: string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const files = $derived(d.attachments ?? []);
	const withheld = $derived(d.package?.withheldAttachments ?? []);
	const fin = $derived(d.package?.financial);
	const kind = (mediaType: string) => (mediaType === 'application/pdf' ? 'PDF' : t('case.files.photo'));
	const size = (bytes: number) => (bytes < 1_000_000 ? `${Math.max(1, Math.round(bytes / 1024))} KB` : `${fmt.number(Math.round(bytes / 104_857.6) / 10)} MB`);
	const amount = (value: number) => (fin?.currency ? fmt.money(value, fin.currency) : fmt.number(value));
</script>

<CaseCard id="files" icon={FolderOpen} title={t('case.files')} class={className}>
	{#if files.length}
		<!-- ADR-098: a card for each file. The small picture is part of the case; opening the file is recorded. -->
		<ul class="grid grid-cols-[repeat(auto-fill,minmax(min(100%,10rem),1fr))] gap-3">
			{#each files as a (a.id)}
				{@const label = a.label ?? a.requirementCode}
				<li class="min-w-0">
					{#if a.available}
						<DocumentViewer href={fileOf(a.id)} name={label} mediaType={a.mediaType} {t} variant="outline" class="h-full w-full flex-col items-stretch justify-start gap-0 overflow-hidden p-0 text-start whitespace-normal md:h-full">
							<FilePicture src={`${fileOf(a.id)}/picture`} mediaType={a.mediaType} />
							<span class="grid gap-0.5 border-t p-2.5"><span class="text-sm font-medium break-words">{label}</span><span class="text-xs font-normal text-muted-foreground">{kind(a.mediaType)}, {size(a.sizeBytes)}</span></span>
							{#snippet details()}
								<p><bdi>{a.fileName}</bdi>, {fmt.dateTime(a.receivedAt)}</p>
								<p>SHA-256 <code class="break-all" dir="ltr">{a.sha256}</code></p>
							{/snippet}
						</DocumentViewer>
					{:else}
						<div class="grid h-full content-start gap-0.5 rounded-lg border border-dashed p-2.5"><span class="text-sm font-medium break-words">{label}</span><span class="text-xs text-muted-foreground">{t('case.attachments.removed')}</span></div>
					{/if}
				</li>
			{/each}
		</ul>
	{/if}
	<!-- ADR-063 (walkthrough item 12): types this country asks for that the traveller's hosting country does not send here. -->
	{#if withheld.length}<ul class={[files.length && 'border-t pt-3']}>{#each withheld as w (w)}<Row title={w} note={t('case.files.withheldHelp')}><Badge variant="warning">{t('case.files.withheld')}</Badge></Row>{/each}</ul>{/if}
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
</CaseCard>
