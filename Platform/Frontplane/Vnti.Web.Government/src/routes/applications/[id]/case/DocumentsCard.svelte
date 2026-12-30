<script lang="ts">
	import { IdCard } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import Field from './Field.svelte';
	import Row from './Row.svelte';
	import { twoLetter } from './logic.js';

	let { p, class: className }: { p: NonNullable<CaseDetail['package']>; class?: string } = $props();
	const { t, f: fmt, status, country } = $derived(i18n(page.data.locale));
	const doc = $derived(p.document);
	const match = $derived(p.evidence.find((e) => e.kind === 'DocumentDataMatch'));
	// ADR-063 (walkthrough items 7 and 9): the home service's clone check, and whether the data match came from a printed MRZ only.
	const printedOnly = $derived(!!match?.method?.startsWith('printed MRZ'));
	const authenticity = $derived(p.evidence.find((e) => e.kind === 'ChipAuthenticity'));
	// ADR-079, ADR-083: the home country's officer checked a passport without a chip, or whose chip could not be read. The texts are SvcDocumentReview.OfficerMethod and UnreadChipMethod.
	const officerMethod = $derived(p.evidence.find((e) => e.kind === 'DocumentAuthenticity' && e.outcome === 'Passed')?.method);
	const officerChecked = $derived(officerMethod?.startsWith('no chip: an officer') ? 'case.chip.officerChecked' : officerMethod?.startsWith('chip not read: an officer') ? 'case.chip.officerCheckedUnread' : null);
	const chipVariant = $derived(doc.chipStatus === 'Verified' ? 'success' : doc.chipStatus === 'Failed' ? 'destructive' : 'warning');
	const kind = (code: string) => {
		const text = t(`case.docType.${code}` as never);
		return text === `case.docType.${code}` ? code : text;
	};
</script>

<CaseCard id="documents" icon={IdCard} title={t('case.documents')} description={`${kind(doc.documentType)}, ${country(twoLetter(doc.issuingCountry))}`} class={className}>
	<dl class="grid grid-cols-2 gap-3">
		<Field label={t('case.docNumber')} mono><bdi dir="ltr">{doc.number}</bdi></Field>
		<Field label={t('case.expires')}>{fmt.date(doc.expiresOn)}</Field>
	</dl>
	<ul class="border-t pt-2.5">
		<Row title={t('case.chip')} note={t(`case.chip.help.${doc.chipStatus ?? 'NotPresent'}` as never)}><Badge variant={chipVariant}>{status(doc.chipStatus)}</Badge></Row>
		{#if officerChecked}<Row title={t('case.officerCheck')} note={t(officerChecked)}><Badge variant="warning">{t('case.byOfficer')}</Badge></Row>{/if}
		{#if authenticity}<Row title={t('case.cloneCheck')} note={t(`case.chip.authenticity.${authenticity.outcome}` as never)}><Badge variant={authenticity.outcome === 'Passed' ? 'success' : authenticity.outcome === 'Failed' ? 'destructive' : 'warning'}>{status(authenticity.outcome)}</Badge></Row>{/if}
		{#if match}<Row title={t('case.typedDetails')} note={t(printedOnly ? (match.outcome === 'Passed' ? 'case.chip.printedMatch' : 'case.chip.printedMismatch') : match.outcome === 'Passed' ? 'case.chip.dataMatch' : 'case.chip.dataMismatch')}><Badge variant={match.outcome === 'Passed' ? (printedOnly ? 'warning' : 'success') : 'destructive'}>{status(match.outcome)}</Badge></Row>{/if}
		{#each p.supportingDocuments ?? [] as sd, i (i)}
			<Row title={`${kind(sd.documentType)}, ${country(twoLetter(sd.issuingCountry))}`} note={`${sd.number}, ${t('case.supportingDocument.note', { date: fmt.date(sd.expiresOn) })}`}><Badge variant="secondary">{t('case.selfDeclared')}</Badge></Row>
		{/each}
	</ul>
</CaseCard>
