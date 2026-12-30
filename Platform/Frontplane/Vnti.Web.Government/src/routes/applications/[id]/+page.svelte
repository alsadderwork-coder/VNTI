<script lang="ts">
	import { Gavel, Hand } from '@lucide/svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { invalidateAll } from '$app/navigation';
	import { page } from '$app/state';
	import ClaimWatch from '#lib/cases/ClaimWatch.svelte';
	import { i18n } from '#lib/i18n.js';
	import { P, can } from '#lib/permissions.js';
	import ActionDialog, { type CaseAction } from './ActionDialog.svelte';
	import ActionBar from './case/ActionBar.svelte';
	import AnswersCard from './case/AnswersCard.svelte';
	import ApplicantCard from './case/ApplicantCard.svelte';
	import Attention from './case/Attention.svelte';
	import CaseHeader from './case/CaseHeader.svelte';
	import DecisionsCard from './case/DecisionsCard.svelte';
	import DocumentsCard from './case/DocumentsCard.svelte';
	import EmploymentCard from './case/EmploymentCard.svelte';
	import FilesCard from './case/FilesCard.svelte';
	import HistoryCard from './case/HistoryCard.svelte';
	import IdentityCard from './case/IdentityCard.svelte';
	import RerunCard from './case/RerunCard.svelte';
	import HomeAssessmentCard from './case/HomeAssessmentCard.svelte';
	import RiskCard from './case/RiskCard.svelte';
	import RulesCard from './case/RulesCard.svelte';
	import ScreeningCard from './case/ScreeningCard.svelte';
	import TravelCard from './case/TravelCard.svelte';
	import { latestChecks, pointsOf, screeningKinds } from './case/logic.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const d = $derived(data.detail);
	const s = $derived(d.summary);
	const reconsidering = $derived(s.status === 'UnderReconsideration');
	const allows = (outcome: string) => !d.allowedOutcomes || d.allowedOutcomes.includes(outcome);
	// ADR-085: every action on a case needs the case claimed by the person acting, supervisors and administrators included.
	const mine = $derived(!!s.claimedBy && s.claimedBy === data.me);
	const employerChanged = $derived((d.openTaskSteps ?? []).includes('employer-change'));
	const decidable = $derived((s.status === 'UnderReview' || reconsidering) && s.claimedBy === data.me);
	// Ahmad 23 December 2026: what the officer can do on this case, in one popup.
	const available = $derived<CaseAction[]>([
		...(mine && employerChanged ? (['employerReview'] as const) : []),
		...(decidable && allows('grant') ? (['grant'] as const) : []),
		...(decidable && allows('refuse') ? (['refuse'] as const) : []),
		...(decidable && allows('requestInformation') ? (['rfi'] as const) : []),
		...(mine && data.canRunAgain && data.workflow?.canRunAgain ? (['runAgain'] as const) : [])
	]);
	let acting = $state(false);
	const fileOf = (id: string) => `/applications/${s.id}/attachments/${id}`;
	// Actions on the case that ask for a reason, each in a dialog.
	let resolving = $state<(typeof d.screeningHits)[number] | null>(null);
	// OP item 8: staff by display name; an actor that is not a staff account (a system job) is shown as it is.
	const nm = (id: string | null | undefined) => (id ? (d.staff?.[id]?.name ?? id) : '');
	const supervisor = $derived(can(data.account, P.applicationsSupervise));
	const canClaim = $derived(!!d.claimable && !s.claimedBy && data.canDecideTrips);
	// ADR-092: the checks an officer asked for run in the background; the page follows them, but never under open work.
	$effect(() => {
		if (!data.workflow?.checkingAgain) return;
		const look = setInterval(() => {
			if (!acting && !resolving && !releasing && !reassigning) void invalidateAll();
		}, 4_000);
		return () => clearInterval(look);
	});
	const canRelease = $derived(!!s.openTaskId && !!s.claimedBy && (mine || supervisor));
	const canReassign = $derived(!!s.openTaskId && supervisor);
	let releasing = $state(false);
	let reassigning = $state(false);
	// OP item 12: a finding and a check named in plain language; the rule's code stays on hover.
	const ruleName = (f: (typeof d.findings)[number]) => (f.kind ? t(`rule.kind.${f.kind}` as never, { subject: f.subject ? (f.kind === 'checkClear' || f.kind === 'activityPassed' ? checkName(f.subject) : status(f.subject)) : '' }) : f.ruleId);
	const checkName = (kind: string) => {
		const key = `case.check.${kind}`;
		const text = t(key as never);
		return text === key ? kind : text;
	};
	// ADR-090: a card stands on the page only when it has something to show.
	const checks = $derived(latestChecks(d));
	const screening = $derived(checks.filter((c) => screeningKinds.includes(c.checkKind)));
	// Payment, card, risk and information requests have their own cards; their runs stay in the history.
	const elsewhere = ['payment', 'cardIssuance', 'riskAssessment', 'requestInformation'];
	const other = $derived(checks.filter((c) => !screeningKinds.includes(c.checkKind) && !elsewhere.includes(c.checkKind)));
	const answers = $derived(d.answers ?? Object.entries(d.package?.answers ?? {}).map(([id, value]) => ({ id, label: id, value, form: null })));
	const points = $derived(pointsOf(d, data.trips));
	const has = $derived({
		employment: !!d.package?.employer || employerChanged || !!d.previousEmployers?.length,
		identity: !!d.package?.evidence.length || other.length > 0,
		screening: screening.length > 0 || d.screeningHits.length > 0,
		answers: answers.length > 0 || d.informationRequests.length > 0,
		files: !!d.attachments?.length || !!d.package?.withheldAttachments?.length || !!d.package?.financial,
		travel: data.trips.length > 0 || !!data.travel?.journeys.length
	});
</script>

<div class="@container grid grid-cols-[minmax(0,1fr)] gap-4">
	<CaseHeader {d} {mine} holder={s.claimant?.name ?? nm(s.claimedBy)} back={data.queue} />

	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#key s.id}<ClaimWatch applicationId={s.id} claim={d.claim} auto={!supervisor} />{/key}
	{#if canClaim && supervisor}<Alert>{t('case.claimFirst')}</Alert>{/if}
	{#if d.claim?.state === 'other'}<Alert>{t('claim.other', { name: d.claim.holder?.name ?? '' })}</Alert>{/if}
	{#if data.workflow?.checkingAgain}<Alert>{t('case.rerun.running')}</Alert>{/if}
	{#if d.retention?.contentRedactedAt}
		<Alert title={t('case.redacted.title')}>{t('case.redacted.text', { when: fmt.dateTime(d.retention.contentRedactedAt) })}</Alert>
	{/if}
	<Attention {d} {points} {ruleName} {checkName} />

	<!-- ADR-090: three columns on a wide screen, two with the last column as a row below on a laptop, one on a phone. The
	     width that counts is the page's own, whether the menu is open or not. Cards grow so that the columns end together. -->
	<div class="grid grid-cols-[minmax(0,1fr)] gap-4 @4xl:grid-cols-[minmax(18rem,22rem)_minmax(0,1fr)] @7xl:grid-cols-[minmax(18rem,1fr)_minmax(0,2.4fr)_minmax(20rem,1.05fr)]">
		<div class="flex min-w-0 flex-col gap-4">
			<ApplicantCard {d} {fileOf} class="grow" />
			{#if d.package}<DocumentsCard p={d.package} class="grow" />{/if}
			{#if has.employment}<EmploymentCard {d} changed={employerChanged} class="grow" />{/if}
		</div>
		<div class="flex min-w-0 flex-col gap-4">
			<RerunCard {d} running={!!data.workflow?.checkingAgain} {checkName} />
			{#if d.findings.length}<RulesCard {d} {ruleName} />{/if}
			<!-- Two columns that fill on their own, so that a short card leaves no gap beside a long one. -->
			<div class="flex grow flex-wrap gap-4">
				{#if has.identity || has.answers}
					<div class="flex min-w-0 flex-[1_1_20rem] flex-col gap-4">
						{#if has.identity}<IdentityCard {d} checks={other} {checkName} class="grow" />{/if}
						{#if has.answers}<AnswersCard {d} {answers} class="grow" />{/if}
					</div>
				{/if}
				{#if has.screening || has.files}
					<div class="flex min-w-0 flex-[1_1_20rem] flex-col gap-4">
						{#if has.screening}<ScreeningCard {d} checks={screening} {checkName} {mine} {nm} onresolve={(h) => (resolving = h)} class="grow" />{/if}
						{#if has.files}<FilesCard {d} {fileOf} class="grow" />{/if}
					</div>
				{/if}
			</div>
		</div>
		<div class="flex min-w-0 flex-col gap-4 @4xl:col-span-2 @4xl:flex-row @7xl:col-span-1 @7xl:flex-col">
			{#if d.risk}<RiskCard risk={d.risk} shared={!!d.tellsOtherCountries} class="@4xl:flex-[1_1_0] @7xl:flex-none" />{/if}
			{#if d.package?.homeAssessment}<HomeAssessmentCard a={d.package.homeAssessment} class="@4xl:flex-[1_1_0] @7xl:flex-none" />{/if}
			<DecisionsCard {d} {nm} {decidable} reasons={data.approvalReasons} class="@4xl:flex-[1_1_0] @7xl:flex-none" />
			<HistoryCard {d} {nm} {mine} countryRequests={data.crossBorder.length} class="@4xl:flex-[1_1_0] @7xl:flex-auto" />
		</div>
	</div>

	{#if has.travel}<TravelCard {d} trips={data.trips} travel={data.travel} {fileOf} />{/if}

	{#snippet actions()}
		{#if canReassign}<Button variant="outline" onclick={() => (reassigning = true)}>{t('case.reassign')}</Button>{/if}
		{#if canRelease}<Button variant="outline" onclick={() => (releasing = true)}>{t('case.release')}</Button>{/if}
		{#if canClaim}<form method="POST" action="?/claim"><Button type="submit" variant={available.length ? 'outline' : 'default'}><Hand />{t('case.claim')}</Button></form>{/if}
		{#if available.length}<Button onclick={() => (acting = true)}><Gavel />{t('case.action.title')}</Button>{/if}
	{/snippet}
	<ActionBar {d} points={points.length} actions={canClaim || available.length || canRelease || canReassign ? actions : undefined} />
</div>

<ActionDialog bind:open={acting} {available} detail={d} forms={data.rfiForms} documents={data.rfiDocuments} />

<FormDialog bind:open={() => resolving !== null, (v) => !v && (resolving = null)} title={t('case.hits.resolve')} description={resolving?.source} action="?/resolveHit" hidden={{ hitId: resolving?.id }} submitLabel={t('case.hits.resolve')} cancelLabel={t('ui.cancel')}>
	<Label>{t('case.hits.resolution')}
		<Select name="resolution">
			<option value="FalsePositive">{t('case.hits.falsePositive')}</option>
			<option value="Confirmed">{t('case.hits.confirmed')}</option>
			<option value="Stale">{t('case.hits.stale')}</option>
		</Select>
	</Label>
	<Label>{t('common.reasonAudited')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>

<FormDialog bind:open={releasing} title={t('case.release')} description={s.applicationNumber} action="?/release" submitLabel={t('case.release')} cancelLabel={t('ui.cancel')}>
	{#if mine}<p class="text-sm text-muted-foreground">{t('case.release.own')}</p>{:else}
		<Label>{t('case.release.reason', { name: s.claimant?.name ?? nm(s.claimedBy) })}<Textarea name="reason" required rows={3} /></Label>
	{/if}
</FormDialog>

<FormDialog bind:open={reassigning} title={t('case.reassign')} description={s.applicationNumber} action="?/reassign" submitLabel={t('case.reassign')} cancelLabel={t('ui.cancel')}>
	<Label>{t('case.reassign.to')}<Select name="accountId" required>
		<option value="" disabled selected>{t('case.reassign.pick')}</option>
		{#each data.assignees as a (a.id)}<option value={a.id} disabled={a.id === s.claimedBy}>{a.name}{a.email && a.email !== a.name ? ` (${a.email})` : ''}</option>{/each}
	</Select></Label>
	<Label>{t('common.reasonAudited')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>
