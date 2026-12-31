<script lang="ts">
	import { Gavel } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { AuthorisationStatusReason, CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import ApprovalActions from '#lib/cases/ApprovalActions.svelte';
	import CaseCard from './CaseCard.svelte';
	import Row from './Row.svelte';

	let { d, nm, decidable, reasons = [], class: className }: { d: CaseDetail; nm: (id: string) => string; decidable: boolean; reasons?: AuthorisationStatusReason[]; class?: string } = $props();
	const { t, f: fmt, status, country } = $derived(i18n(page.data.locale));
	const x = $derived(d.decision);
	const first = $derived(d.package?.firstApprovedBy);
	const auth = $derived(d.authorisation);
	const sub = $derived(d.submission);
	const renews = $derived(d.package?.renewsApplicationNumber);
	const earlier = $derived(d.earlierApproval);
	// Of an own citizen the Travel card names the countries (ADR-097).
	const others = $derived(sub?.stage === 'firstApproval' && d.summary.kind !== 'citizens' ? sub.waitingDestinations : []);
	const sameTime = $derived(d.taskDueAt?.slice(0, 16) === d.summary.decisionDueAt?.slice(0, 16));
	const reason = $derived.by(() => {
		const label = d.decisionReasons?.find((r) => r.code === x?.reasonCode)?.label;
		return label?.[page.data.locale] ?? label?.en ?? x?.reasonCode ?? '';
	});
	const outcomes = $derived(d.allowedOutcomes ? t('case.task.allowed', { outcomes: d.allowedOutcomes.map((o) => t(`case.task.outcome.${o}` as never)).join(t('common.listSeparator')) }) : undefined);
</script>

<CaseCard id="decisions" icon={Gavel} title={t('case.decisions')} description={t('case.decisions.help')} class={className}>
	{#if d.summary.status === 'UnderReconsideration'}<p class="rounded-lg border border-warning/40 bg-warning-subtle px-3 py-2 text-sm">{t('case.reconsideration.text')}</p>{/if}
	<ul>
		{#if x}
			<Row title={x.stage === 'Reconsideration' ? t('case.decision.onReconsideration') : t('case.decisions.this')} note={t(x.automated ? 'case.decision.automatedBy' : 'case.decision.officerBy', { name: nm(x.decidedBy), when: fmt.dateTime(x.decidedAt), reason })}><Badge variant={x.outcome === 'Grant' ? 'success' : 'destructive'}>{status(x.outcome === 'Grant' ? 'Granted' : 'Refused')}</Badge></Row>
			{#if x.reasonText}<Row title={t('case.decision.internalNote')} note={x.reasonText} />{/if}
			{#if x.travellerNote}<Row title={t('case.decisions.travellerNote')} note={x.travellerNote} />{/if}
			{#if x.noteForCountries}<Row title={t('case.decision.countriesNote')} note={x.noteForCountries} />{/if}
		{:else}
			<Row title={t('case.decisions.this')} note={decidable ? outcomes : undefined}><Badge variant="secondary">{t('case.decisions.none')}</Badge></Row>
			{#if decidable && d.taskDueAt && !sameTime}<Row title={t('case.task.due', { when: fmt.dateTime(d.taskDueAt) })} />{/if}
		{/if}
		{#if auth}
			<Row title={t('case.decisions.authorisation', { number: auth.authorisationNumber })} note={t('common.range', { from: fmt.date(auth.validFrom), to: fmt.endDate(auth.validUntil) })}><Badge variant={statusVariant(auth.status) as never}>{status(auth.status)}</Badge>{#if auth.fastTrack}<Badge variant="success">{t('case.fastTrack')}</Badge>{/if}</Row>
			{#if auth.border}
				{@const b = auth.border}
				<Row title={t('case.decisions.border')} note={[b.state === 'Failing' ? t('case.border.failing', { attempts: b.attempts, next: fmt.dateTime(b.nextAttemptAt) }) : '', b.syncedAt ? t('case.border.synced', { revision: b.syncedRevision ?? 0, at: fmt.dateTime(b.syncedAt) }) : ''].filter(Boolean).join('. ')}><Badge variant={b.state === 'Synced' ? 'success' : b.state === 'Failing' ? 'destructive' : 'secondary'}>{t(`case.border.${b.state}`)}</Badge></Row>
			{/if}
		{/if}
		{#if !x && d.summary.decisionDueAt}<Row title={t('case.head.decideBy')} note={d.summary.decisionPausedAt ? t('case.head.clockStopped') : fmt.dateTime(d.summary.decisionDueAt)} />{/if}
		{#if renews}
			<Row title={t('case.renews', { number: renews })} note={earlier ? t('case.renews.note', { number: earlier.authorisationNumber, granted: fmt.date(earlier.grantedAt), ends: fmt.endDate(earlier.validUntil) }) : t('case.renews.unknown')}>
				{#if earlier}<Badge variant={statusVariant(earlier.status) as never}>{status(earlier.status)}</Badge><a class="text-sm font-medium text-primary hover:underline" href={`/applications/${earlier.applicationId}`}>{t('case.renews.open')}</a>{/if}
			</Row>
		{/if}
		{#if first}<Row title={t('case.firstApproved')} note={t(first.kind === 'home' ? 'case.firstApproved.home' : 'case.firstApproved.primary', { country: country(first.country), date: fmt.date(first.approvedAt) })}><Badge variant="success">{status('Granted')}</Badge></Row>{/if}
		{#each d.previousDecisions ?? [] as p (p.applicationNumber + p.stage)}
			<Row title={t('case.decisions.earlier', { number: p.applicationNumber })} note={[fmt.date(p.decidedAt), p.productCode, t(`case.previous.matched.${p.matchedOn}`), p.stage === 'Reconsideration' ? t('case.previous.reconsidered') : ''].filter(Boolean).join(', ')}>
				<Badge variant={p.outcome === 'Grant' ? 'success' : 'destructive'}>{status(p.outcome === 'Grant' ? 'Granted' : 'Refused')}</Badge>{#if p.revoked}<Badge variant="warning">{t('case.previous.revoked')}</Badge>{/if}
			</Row>
		{/each}
		{#if others.length}
			<Row title={t(d.decision ? 'case.decisions.others' : 'case.decisions.waiting')} note={others.map((w) => country(w.country)).join(t('common.listSeparator'))}><Badge variant={d.decision ? 'secondary' : 'warning'}>{others.length}</Badge></Row>
		{/if}
		{#if d.payment}<Row title={t('case.decisions.fee')} note={fmt.dateTime(d.payment.completedAt)}><Badge variant={d.payment.status === 'Paid' ? 'success' : 'outline'}>{fmt.money(d.payment.amount, d.payment.currency)}, {status(d.payment.status)}</Badge></Row>{/if}
		{#if sub?.paidTo}<Row title={d.payment ? t('case.submission') : t('case.decisions.fee')} note={t('case.submission.paidTo', { country: country(sub.paidTo) })} />{/if}
		{#if sub?.collectedForOthers}<Row title={t('case.submission')} note={t('case.submission.collected', { amount: String(sub.collectedForOthers) })} />{/if}
	</ul>
	{#if auth && (d.approvalActions || auth.status !== 'Active')}
		<div class="grid gap-2 border-t pt-3"><ApprovalActions approval={{ id: auth.id, number: auth.authorisationNumber, status: auth.status, suspendedUntil: auth.suspendedUntil, reasonCode: auth.statusReasonCode }} may={d.approvalActions} {reasons} /></div>
	{/if}
</CaseCard>
