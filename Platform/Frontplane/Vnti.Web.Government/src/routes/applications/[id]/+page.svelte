<script lang="ts">
	import { ArrowLeftRight, ClipboardCheck, FileText, Gavel, History, Plane, Receipt, UserRound, FolderCheck } from '@lucide/svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Tabs from '@vnti/ui/tabs.svelte';
	import { dimensions, statusVariant } from '#lib/index.js';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { pick } from '@vnti/ui/content-languages';
	import { P, can } from '#lib/permissions.js';
	import type { PageProps } from './$types';

	const riskVariant = (level: string) => (level === 'low' ? 'success' : level === 'medium' ? 'warning' : 'destructive');

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const d = $derived(data.detail);
	const s = $derived(d.summary);
	const latestRound = $derived(Math.max(0, ...d.findings.map((f) => f.round)));
	const findings = $derived(d.findings.filter((f) => f.round === latestRound));
	const reconsidering = $derived(s.status === 'UnderReconsideration');
	const allows = (outcome: string) => !d.allowedOutcomes || d.allowedOutcomes.includes(outcome);
	const decidable = $derived((s.status === 'UnderReview' || reconsidering) && s.claimedBy === data.me);
	// ADR-063 (walkthrough item 13): the officer picks a reason from the country's list for the chosen outcome.
	// Ahmad 23 December 2026: one action bar at the bottom of the case. The officer picks what to do in one card, and the
	// bar's one button sends it.
	type CaseAction = 'grant' | 'refuse' | 'rfi' | 'employerReview' | 'returnToStep' | 'terminate';
	const available = $derived<CaseAction[]>([
		...(s.openTaskStep === 'employer-change' ? (['employerReview'] as const) : []),
		...(decidable && allows('grant') ? (['grant'] as const) : []),
		...(decidable && allows('refuse') ? (['refuse'] as const) : []),
		...(decidable && allows('requestInformation') ? (['rfi'] as const) : []),
		...(data.workflow?.returnTargets.length ? (['returnToStep'] as const) : []),
		...(data.workflow?.canTerminate ? (['terminate'] as const) : [])
	]);
	let picked = $state<CaseAction | null>(null);
	const action = $derived(picked && available.includes(picked) ? picked : (available[0] ?? null));
	const post = $derived(action === 'grant' || action === 'refuse' ? 'decide' : action);
	const actionLabel = (a: CaseAction) =>
		({ grant: t('case.decision.grant'), refuse: t('case.decision.refuse'), rfi: t('case.rfi'), employerReview: t('case.employer.complete'), returnToStep: t('wfc.returnTo'), terminate: t('wfc.terminate') })[a];
	const sendLabel = $derived(
		action === null ? '' : { grant: t('case.decision.record'), refuse: t('case.decision.record'), rfi: t('case.rfi.send'), employerReview: t('case.employer.complete'), returnToStep: t('wfc.return'), terminate: t('wfc.terminate') }[action]
	);
	const reasons = $derived((d.decisionReasons ?? []).filter((r) => r.outcome === action));
	const chipVariant = (value: string | undefined) => (value === 'Verified' ? 'success' : value === 'Failed' ? 'destructive' : 'warning') as never;
	const dataMatch = $derived(d.package?.evidence.find((e) => e.kind === 'DocumentDataMatch'));
	// ADR-063 (walkthrough items 7 and 9): the home service's clone check, and whether the data match came from a printed MRZ only.
	const authenticity = $derived(d.package?.evidence.find((e) => e.kind === 'ChipAuthenticity'));
	const printedOnly = $derived(!!dataMatch?.method?.startsWith('printed MRZ'));
	// Actions on the case that ask for a reason, each in a dialog.
	let holding = $state(false);
	let rfiDocuments = $state<string[]>([]);
	let refunding = $state(false);
	let resolving = $state<(typeof d.screeningHits)[number] | null>(null);
	// OP item 8: staff by display name; an actor that is not a staff account (a system job) is shown as it is.
	const nm = (id: string | null | undefined) => (id ? (d.staff?.[id]?.name ?? id) : '');
	const supervisor = $derived(can(data.account, P.applicationsSupervise));
	const mine = $derived(!!s.claimedBy && s.claimedBy === data.me);
	const canClaim = $derived(!!s.openTaskId && !s.claimedBy);
	const canRelease = $derived(!!s.openTaskId && !!s.claimedBy && (mine || supervisor));
	const canReassign = $derived(!!s.openTaskId && supervisor);
	const canHold = $derived(can(data.account, P.authorisationsManage) && !d.retention?.contentRedactedAt);
	const canRefund = $derived(can(data.account, P.paymentsRefund) && !!d.payment && (d.payment.status === 'Paid' || d.payment.status === 'PartiallyRefunded') && d.payment.refundRequestedAmount < d.payment.amount);
	let releasing = $state(false);
	let reassigning = $state(false);
	// OP item 12: a finding named in plain language; the rule's code stays on hover.
	const ruleName = (f: (typeof d.findings)[number]) => (f.kind ? t(`rule.kind.${f.kind}` as never, { subject: f.subject ? status(f.subject) : '' }) : f.ruleId);
	// OP item 14: one long page, or four tabs; the choice is remembered on this computer.
	const views = ['overview', 'findings', 'decision', 'history'] as const;
	let layout = $state<'single' | 'tabs'>('single');
	let tab = $state<string>('overview');
	let restored = false;
	$effect(() => {
		const current = layout;
		if (!restored) {
			restored = true;
			if (localStorage.getItem('vnti-case-layout') === 'tabs') layout = 'tabs';
			return;
		}
		localStorage.setItem('vnti-case-layout', current);
	});
	const show = (section: (typeof views)[number]) => layout === 'single' || tab === section;
	// Ahmad 22 December 2026: the employment status first; the company only where the traveller names one.
	const employerLine = (e: { organisation: string; role: string; country: string; registrationNumber: string | null; status?: string | null }) =>
		[t(`employment.${e.status ?? 'employed'}` as never), e.organisation, e.role, e.country, e.registrationNumber].filter(Boolean).join(' · ');
</script>

<div class="grid gap-6">
	<PageHeader
		title={s.applicationNumber}
		mono
		icon={FileText}
		backHref="/applications"
		backLabel={t('apps.title')}
		subtitle={`${s.productCode} v${s.productVersion}${d.package?.renewsApplicationNumber ? ` · ${t('case.renews', { number: d.package.renewsApplicationNumber })}` : ''} · ${t('case.received', { when: when(s.receivedAt) })}`}>
		{#snippet badges()}
			<Badge variant={statusVariant(s.status) as never}>{status(s.status)}</Badge>
			{#if s.expedited}<Badge variant="warning">{t('case.expedited')}</Badge>{/if}
			{#if s.priority}<Badge variant="outline">{t('apps.priority')}</Badge>{/if}
			{#if d.risk}<Badge variant={riskVariant(d.risk.level) as never}>{t('case.risk', { level: t(`risk.level.${d.risk.level}`) })}</Badge>{/if}
			{#if d.submission?.stage === 'firstApproval'}<Badge variant="secondary">{t(d.submission.firstApprovalKind === 'home' ? 'case.stage.home' : 'case.stage.primary')}</Badge>{/if}
			{#if s.claimedBy}<Badge variant="secondary"><span title={s.claimant?.email ?? undefined}>{mine ? t('case.claimedByYou') : t('case.claimedBy', { name: s.claimant?.name ?? nm(s.claimedBy) })}</span></Badge>{/if}
		{/snippet}
	</PageHeader>

	{#if d.submission?.stage === 'firstApproval' && d.submission.waitingDestinations.length}
		<!-- OP item 9: who is waiting on this country's decision, at the top of the case. -->
		<Alert title={t('case.waitingBanner.title')}>{t('case.waitingBanner.text', { countries: d.submission.waitingDestinations.map((w) => w.country).join(t('common.listSeparator')) })}</Alert>
	{/if}

	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<div class="flex flex-wrap items-center justify-between gap-3">
		{#if layout === 'tabs'}
			<Tabs bind:value={tab} items={views.map((v) => ({ value: v, label: t(`case.tab.${v}`) }))} />
		{:else}<span></span>{/if}
		<div class="inline-flex rounded-lg border bg-card p-1 text-sm" role="group" aria-label={t('case.layout')}>
			<button type="button" class="rounded-md px-3 py-1 {layout === 'single' ? 'bg-primary/10 text-primary' : 'text-muted-foreground'}" aria-pressed={layout === 'single'} onclick={() => (layout = 'single')}>{t('case.layout.single')}</button>
			<button type="button" class="rounded-md px-3 py-1 {layout === 'tabs' ? 'bg-primary/10 text-primary' : 'text-muted-foreground'}" aria-pressed={layout === 'tabs'} onclick={() => (layout = 'tabs')}>{t('case.layout.tabs')}</button>
		</div>
	</div>

	<section class="grid gap-6" class:hidden={!show('overview')}>

	{#if d.previousDecisions?.length}
		<Card class="p-4 sm:p-5">
			<h2 class="flex items-center gap-2 font-semibold"><History class="size-4" />{t('case.previous.title')}</h2>
			<p class="text-sm text-muted-foreground">{t('case.previous.help')}</p>
			<ul class="mt-2 grid gap-1 text-sm">
				{#each d.previousDecisions as p (p.applicationNumber)}
					<li class="flex flex-wrap items-center gap-2">
						<Badge variant={p.outcome === 'Grant' ? 'success' : 'destructive'}>{t(p.outcome === 'Grant' ? 'case.previous.granted' : 'case.previous.refused', { when: fmt.date(p.decidedAt) })}</Badge>
						<span class="font-mono text-xs">{p.applicationNumber}</span>
						<span class="text-muted-foreground">{p.productCode} · {t(`case.previous.matched.${p.matchedOn}` as never)}{p.stage === 'Reconsideration' ? ` · ${t('case.previous.reconsidered')}` : ''}</span>
						{#if p.revoked}<Badge variant="warning">{t('case.previous.revoked')}</Badge>{/if}
					</li>
				{/each}
			</ul>
		</Card>
	{/if}

	{#if d.submission || d.risk}
		<div class="grid gap-4 md:grid-cols-2">
			{#if d.submission}
				<Card class="p-4 sm:p-5">
					<h2 class="font-semibold">{t('case.submission')}</h2>
					{#if d.submission.stage === 'firstApproval'}
						<p class="text-sm">{t(d.submission.firstApprovalKind === 'home' ? 'case.submission.home' : 'case.submission.primary')}</p>
						{#if d.submission.collectedForOthers}
							<p class="text-sm text-muted-foreground">{t(d.submission.collectedShareRefunded ? 'case.submission.collectedRefunded' : 'case.submission.collected', { amount: String(d.submission.collectedForOthers) })}</p>
						{/if}
					{:else if d.submission.paidTo}
						<p class="text-sm">{t('case.submission.paidTo', { country: d.submission.paidTo })}</p>
					{/if}
				</Card>
			{/if}
			{#if d.risk}
				<Card class="p-4 sm:p-5">
					<h2 class="font-semibold">{t('case.riskTitle')}</h2>
					<p class="text-sm">{t('case.riskScore', { level: t(`risk.level.${d.risk.level}`), likelihood: d.risk.likelihood, severity: d.risk.severity })}</p>
					{#if d.risk.matrix}<p class="text-xs text-muted-foreground">{t('case.riskMatrix')} <code dir="ltr">{d.risk.matrix}</code></p>{/if}
					{#if d.risk.matched.length}
						<ul class="list-disc ps-5 text-sm text-muted-foreground">
							{#each d.risk.matched as m (m.id)}<li>{m.name}: {t(`risk.${m.axis}`)} {m.score}</li>{/each}
						</ul>
					{:else}<p class="text-sm text-muted-foreground">{t('case.riskNone')}</p>{/if}
					<p class="text-xs text-muted-foreground">{t('case.riskOwn')}</p>
				</Card>
			{/if}
		</div>
	{/if}

	{#if s.openTaskStep === 'employer-change'}
		<Alert title={t('case.employer.changed')}>
			<p class="text-sm">{t('case.employer.changedText')}</p>
			{#if d.package?.employer}<p class="mt-1 text-sm font-medium">{employerLine(d.package.employer)}</p>{:else}<p class="mt-1 text-sm">{t('case.employer.removed')}</p>{/if}
		</Alert>
	{/if}
	{#if d.retention?.contentRedactedAt}
		<Alert title={t('case.redacted.title')}>{t('case.redacted.text', { when: when(d.retention.contentRedactedAt) })}</Alert>
	{/if}
	{#if d.retention?.legalHold}
		<Alert title={t('case.hold.title')}>{d.retention.legalHoldReason} {t('case.hold.text')}</Alert>
	{/if}

	<div class="grid gap-6 lg:grid-cols-2">
		<Card>
			<CardHeader icon={UserRound}><CardTitle>{t('case.applicant')}</CardTitle><CardDescription>{t('case.applicant.description', { subject: d.package?.subjectId ?? '' })}</CardDescription></CardHeader>
			<CardContent class="details-grid text-sm">
				<div class="text-muted-foreground">{t('case.name')}</div><div><bdi>{d.package?.applicant.givenNames} {d.package?.applicant.surname}</bdi></div>
				<div class="text-muted-foreground">{t('case.dateOfBirth')}</div><div>{d.package?.applicant.dateOfBirth}</div>
				<div class="text-muted-foreground">{t('apps.nationality')}</div><div>{d.package?.applicant.nationality}</div>
				{#if d.package?.applicant.verification}
					<!-- ADR-061 decisions 4 and 5: internal only; the traveller never sees this label. -->
					<div class="text-muted-foreground">{t('case.verification')}</div>
					<div>
						<Badge variant={d.package.applicant.verification === 'verified' ? 'success' : 'warning'}>{t(`case.verification.${d.package.applicant.verification}`)}</Badge>
						{#if d.package.applicant.vettingBasis}<span class="ms-1 text-xs text-muted-foreground">{t(`case.basis.${d.package.applicant.vettingBasis}`)}</span>{/if}
						{#each d.package.applicant.confirmations ?? [] as c (c.country)}
							<div class="text-xs text-muted-foreground">{t('case.confirmedInPerson', { country: c.country, date: fmt.date(c.confirmedAt) })}</div>
						{/each}
						{#if d.package.applicant.residence}
							<div class="text-xs text-muted-foreground">{t('case.residence', { country: d.package.applicant.residence.country, date: fmt.date(d.package.applicant.residence.validUntil) })}</div>
						{/if}
					</div>
				{/if}
				<div class="text-muted-foreground">{t('case.document')}</div><div class="font-mono"><bdi dir="ltr">{d.package?.document.documentType} {d.package?.document.issuingCountry} {d.package?.document.number}</bdi></div>
				<div class="text-muted-foreground">{t('case.expires')}</div><div>{d.package?.document.expiresOn}</div>
				<div class="text-muted-foreground">{t('case.chip')}</div>
				<div>
					<!-- ADR-063 (walkthrough item 8): chip status for the officer, with whether the typed details match the chip. -->
					<Badge variant={chipVariant(d.package?.document.chipStatus)}>{status(d.package?.document.chipStatus)}</Badge>
					<span class="ms-1 text-xs text-muted-foreground">{t(`case.chip.help.${d.package?.document.chipStatus ?? 'NotPresent'}` as never)}</span>
					{#if authenticity}
						<div class="text-xs" title={authenticity.method ?? ''}>
							<Badge variant={authenticity.outcome === 'Passed' ? 'success' : authenticity.outcome === 'Failed' ? 'destructive' : 'warning'}>{t(`case.chip.authenticity.${authenticity.outcome}` as never)}</Badge>
						</div>
					{/if}
					{#if dataMatch}
						<div class="text-xs">
							<Badge variant={dataMatch.outcome === 'Passed' ? (printedOnly ? 'warning' : 'success') : 'destructive'}>{t(printedOnly ? (dataMatch.outcome === 'Passed' ? 'case.chip.printedMatch' : 'case.chip.printedMismatch') : dataMatch.outcome === 'Passed' ? 'case.chip.dataMatch' : 'case.chip.dataMismatch')}</Badge>
						</div>
					{/if}
				</div>
				{#if d.package?.employer}
					<div class="text-muted-foreground">{t('case.employer')}</div>
					<div>{employerLine(d.package.employer)} <span class="text-xs text-muted-foreground">{t('case.selfDeclared')}</span></div>
				{/if}
				{#if d.package?.contact}
					<div class="text-muted-foreground">{t('case.contact')}</div>
					<div>{[d.package.contact.addressLine1, d.package.contact.addressLine2, d.package.contact.city, d.package.contact.region, d.package.contact.postalCode, d.package.contact.country].filter(Boolean).join(', ')} · <span dir="ltr">{d.package.contact.phone}</span> <span class="text-xs text-muted-foreground">{t('case.selfDeclared')}</span></div>
				{/if}
				{#if d.package?.firstApprovedBy}
					<div class="text-muted-foreground">{t('case.firstApproved')}</div>
					<div>{t(d.package.firstApprovedBy.kind === 'home' ? 'case.firstApproved.home' : 'case.firstApproved.primary', { country: d.package.firstApprovedBy.country, date: fmt.date(d.package.firstApprovedBy.approvedAt) })}</div>
				{/if}
				{#each d.package?.applicant.names ?? [] as n, i (i)}
					<div class="text-muted-foreground">{t('case.nameIn', { script: n.script, purpose: n.purpose })}</div>
					<div><bdi>{n.givenNames} {n.surname}</bdi>{#if n.transliterationScheme}<span class="text-xs text-muted-foreground"> ({n.transliterationScheme})</span>{/if} <span class="text-xs text-muted-foreground">{t('case.selfDeclared')}</span></div>
				{/each}
				{#each d.package?.supportingDocuments ?? [] as sd, i (i)}
					<div class="text-muted-foreground">{t('case.supportingDocument')}</div>
					<div class="font-mono">{sd.documentType} {sd.issuingCountry} {sd.number} <span class="font-sans text-xs text-muted-foreground">{t('case.supportingDocument.note', { date: sd.expiresOn })}</span></div>
				{/each}
				{#if d.answers}
					{#each d.answers as a (a.id)}
						<div class="text-muted-foreground">{a.label}{#if a.form} <span class="text-xs">({a.form})</span>{/if}</div><div><bdi>{a.value}</bdi></div>
					{/each}
				{:else}
					{#each Object.entries(d.package?.answers ?? {}) as [k, v] (k)}
						<div class="text-muted-foreground">{k}</div><div><bdi>{v}</bdi></div>
					{/each}
				{/if}
			</CardContent>
		</Card>

		{#if data.trips.length}
			<Card>
				<CardHeader icon={Plane}><CardTitle>{t('case.trips')}</CardTitle><CardDescription>{t('case.trips.description')}</CardDescription></CardHeader>
				<CardContent>
					<Table columns={[t('case.trips.service'), t('case.trips.date'), t('case.trips.declared'), t('apps.status'), t('case.trips.reasons')]}>
							{#each data.trips as trip (trip.id)}
								<tr>
									<td>{t(`case.trips.mode.${trip.mode}`)}{trip.serviceNumber ? ` · ${trip.serviceNumber}` : ''}{trip.carrier ? ` · ${trip.carrier}` : ''}{#if trip.departureAt}<div class="text-xs text-muted-foreground">{t('case.trips.departs', { when: when(trip.departureAt) })}</div>{/if}</td>
									<td><span dir="ltr">{trip.arrivalDate}</span></td>
									<td class="text-xs">
										{#if trip.purpose}<div>{t('case.trips.purpose', { code: trip.purpose })}</div>{/if}
										{#if trip.stayDays}<div>{t('case.trips.stay', { days: trip.stayDays })}</div>{/if}
										<div class="text-muted-foreground">{trip.identityRechecked ? t('case.trips.identityRechecked') : t('case.trips.identityNotRechecked')}</div>
									</td>
									<td>
										<Badge variant={trip.status === 'Clear' ? 'success' : trip.status === 'ActionNeeded' ? 'destructive' : trip.status === 'AwaitingOfficer' ? 'warning' : 'outline'}>{t(`case.trips.status.${trip.status}`)}</Badge>
										{#if trip.decidedBy}<div class="mt-1 text-xs text-muted-foreground">{t('case.trips.decidedBy', { name: trip.decidedBy })}</div>{/if}
										{#if trip.status === 'AwaitingOfficer' && data.canDecideTrips}
											<form method="POST" action="?/tripDecision" class="mt-2 flex flex-wrap gap-2">
												<input type="hidden" name="checkId" value={trip.id} />
												<Button size="sm" type="submit" name="clear" value="true">{t('case.trips.clear')}</Button>
												<Button size="sm" variant="outline" type="submit" name="clear" value="false">{t('case.trips.actionNeeded')}</Button>
											</form>
										{/if}
									</td>
									<td class="font-mono text-xs text-muted-foreground">{trip.reasons.join(', ')}</td>
								</tr>
							{/each}
					</Table>
					<p class="mt-3 text-xs text-muted-foreground">{t('case.trips.noAnswer')}</p>
				</CardContent>
			</Card>
		{/if}

		<Card>
			<CardHeader icon={FolderCheck}><CardTitle>{t('case.evidence')}</CardTitle><CardDescription>{t('case.evidence.description')}</CardDescription></CardHeader>
			<CardContent>
				<Table columns={[t('case.evidence.kind'), t('case.evidence.outcome'), { label: t('case.evidence.confidence'), end: true }, t('case.evidence.provider')]}>
						{#each d.package?.evidence ?? [] as e (e.kind + e.observedAt)}
							<tr>
								<td>{status(e.kind)}</td>
								<td><Badge variant={e.outcome === 'Passed' ? 'success' : e.outcome === 'Failed' ? 'destructive' : 'warning'}>{status(e.outcome)}</Badge></td>
								<td class="end text-xs">{e.confidence ?? ''}</td>
								<td class="text-xs text-muted-foreground">{e.provider}</td>
							</tr>
						{/each}
				</Table>
				{#if d.attachments?.length}
					<div class="mt-4 text-sm font-medium">{t('case.attachments')}</div>
					<p class="text-xs text-muted-foreground">{t('case.attachments.description')}</p>
					<ul class="mt-2 grid gap-1.5">
						{#each d.attachments as a (a.id)}
							<li class="flex flex-wrap items-center gap-2 rounded-lg border px-3 py-2 text-sm">
								<span class="font-medium">{a.label ?? a.requirementCode}</span>
								<span class="min-w-0 text-xs break-all text-muted-foreground" dir="auto">{a.fileName}</span>
								<span class="text-xs text-muted-foreground">{Math.max(1, Math.round(a.sizeBytes / 1024))} KB</span>
								{#if a.available}
									<a class="ms-auto text-sm font-medium text-primary underline-offset-4 hover:underline" href={`/applications/${s.id}/attachments/${a.id}`} download>{t('case.attachments.open')}</a>
								{:else}
									<span class="ms-auto text-xs text-muted-foreground">{t('case.attachments.removed')}</span>
								{/if}
								<code class="w-full truncate text-[11px] text-muted-foreground" title={a.sha256}>SHA-256 {a.sha256}</code>
							</li>
						{/each}
					</ul>
				{/if}
				{#if d.package?.withheldAttachments?.length}
					<!-- ADR-063 (walkthrough item 12): types this country asks for that the traveller's hosting country does not send here. -->
					<Alert class="mt-3">{t('case.attachments.withheld', { types: d.package.withheldAttachments.join(', ') })}</Alert>
				{/if}
				{#if d.package?.financial}
					{@const fin = d.package?.financial}
					<div class="mt-4 text-sm font-medium">{t('case.financial')}</div>
					<p class="text-xs text-muted-foreground">{fin.method === 'open-banking' ? t('case.financial.bank') : t('case.financial.document')}</p>
					<div class="details-grid mt-2 text-sm">
						{#if fin.documentClass}<div class="text-muted-foreground">{t('case.document')}</div><div>{status(fin.documentClass)}</div>{/if}
						{#if fin.periodStart}<div class="text-muted-foreground">{t('case.financial.period')}</div><div>{t('common.range', { from: fin.periodStart, to: fin.periodEnd ?? '' })}</div>{/if}
						{#if fin.averageBalance !== null}<div class="text-muted-foreground">{t('case.financial.average')}</div><div>{fin.averageBalance} {fin.currency}</div>{/if}
						{#if fin.minimumBalance !== null}<div class="text-muted-foreground">{t('case.financial.minimum')}</div><div>{fin.minimumBalance} {fin.currency}</div>{/if}
						{#if fin.closingBalance !== null}<div class="text-muted-foreground">{t('case.financial.closing')}</div><div>{fin.closingBalance} {fin.currency}</div>{/if}
						{#if fin.recurringIncome !== null}<div class="text-muted-foreground">{t('case.financial.income')}</div><div>{fin.recurringIncome ? t('case.financial.incomeYes', { amount: fin.monthlyIncome ?? '' }) : t('case.financial.incomeNo')}</div>{/if}
						{#if fin.minFieldConfidence !== null}<div class="text-muted-foreground">{t('case.financial.confidence')}</div><div>{fin.minFieldConfidence}</div>{/if}
						{#if fin.issues}<div class="text-muted-foreground">{t('case.financial.issues')}</div><div>{fin.issues.length === 0 ? t('common.none') : fin.issues.join(', ')}</div>{/if}
					</div>
				{/if}
				<div class="mt-4 mb-2 text-sm font-medium">{t('case.checks')}</div>
				<Table columns={[t('case.checks.check'), t('case.checks.result'), t('case.evidence.provider')]}>
						{#each d.checks as c (c.checkKind + c.completedAt)}
							<tr>
								<td>{c.checkKind}</td>
								<td><Badge variant={c.status === 'Unavailable' ? 'warning' : statusVariant(c.resultCode) as never}>{c.status === 'Unavailable' ? status('Unavailable') : status(c.resultCode)}</Badge></td>
								<td class="text-xs text-muted-foreground">{c.provider} {c.reference ?? ''} {when(c.completedAt)}{#if c.detail}<div>{c.detail}</div>{/if}</td>
							</tr>
						{:else}
							<tr><td colspan="3" class="text-muted-foreground">{t('case.checks.none')}</td></tr>
						{/each}
				</Table>
				{#if d.screeningHits.length}
					<div class="mt-4 text-sm font-medium">{t('case.hits')}</div>
					<p class="text-xs text-muted-foreground">{t('case.hits.description')}</p>
					{#each d.screeningHits as h (h.id)}
						<div class="mt-2 grid gap-1 rounded-lg border p-3 text-sm">
							<div class="flex flex-wrap items-center justify-between gap-2">
								<span class="font-medium">{h.source} <span class="text-xs text-muted-foreground">({h.sourceKind}, {t('case.hits.list', { version: h.listVersion })})</span></span>
								<Badge variant={(h.status === 'Unresolved' ? 'warning' : 'outline') as never}>{status(h.status)}</Badge>
							</div>
							<div class="text-xs">{t('case.hits.match', { type: status(h.matchType), confidence: h.confidence.toFixed(2), when: when(h.observedAt) })}</div>
							{#if h.matchedName}<div class="text-xs"><Badge variant="outline">{t('case.hit.matchedName', { name: h.matchedName === 'passport' ? t('case.hit.passportName') : `${t(`case.hit.purpose.${h.matchedName.split(':')[0]}` as never)} (${h.matchedName.split(':')[1] ?? ''})` })}</Badge></div>{/if}
							<div class="font-mono text-xs break-words"><bdi dir="ltr">{h.matchAttributes}</bdi></div>
							{#if h.status === 'Unresolved' && (mine || supervisor)}
								<!-- OP item 15: only the officer holding the case, or a supervisor, resolves a hit. -->
								<div class="mt-1"><Button size="sm" variant="outline" onclick={() => (resolving = h)}>{t('case.hits.resolve')}</Button></div>
							{:else if h.status !== 'Unresolved'}
								<div class="text-xs text-muted-foreground">{t('case.hits.resolvedBy', { name: nm(h.resolvedBy), resolution: h.resolution ?? '' })}</div>
							{/if}
						</div>
					{/each}
				{/if}
			</CardContent>
		</Card>
	</div>

	</section>

	<section class="grid gap-6" class:hidden={!show('findings')}>
	<Card>
		<CardHeader icon={ClipboardCheck}>
			<CardTitle>{t('case.findings')}</CardTitle>
			<CardDescription>{latestRound > 1 ? t('case.findings.descriptionRound', { version: s.productVersion, round: latestRound }) : t('case.findings.description', { version: s.productVersion })}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
			{#each dimensions as dim (dim)}
				{@const items = findings.filter((f) => f.dimension === dim)}
				<div class="rounded-lg border p-4">
					<div class="mb-2 text-sm font-medium">{status(dim)}</div>
					{#each items as f (f.ruleId)}
						<div class="mb-2 text-sm">
							<div class="flex items-start justify-between gap-2"><span class="min-w-0 break-words" title={f.ruleId}>{ruleName(f)}</span><Badge variant={statusVariant(f.outcome) as never}>{status(f.outcome)}</Badge></div>
							<div class="text-xs text-muted-foreground">{f.explanation}</div>
						</div>
					{:else}
						<div class="text-xs text-muted-foreground">{t('case.findings.none')}</div>
					{/each}
				</div>
			{/each}
		</CardContent>
	</Card>

	</section>

	<section class="grid gap-6" class:hidden={!show('decision')}>
	{#if reconsidering}
		<Alert title={t('case.reconsideration.title')}>{t('case.reconsideration.text')}</Alert>
	{/if}

	{#if decidable && d.taskDueAt}
		<Alert title={t('case.task.due', { when: when(d.taskDueAt) })}>{d.allowedOutcomes ? t('case.task.allowed', { outcomes: d.allowedOutcomes.map((o) => t(`case.task.outcome.${o}` as never)).join(', ') }) : ''}</Alert>
	{:else if decidable && d.allowedOutcomes}
		<Alert>{t('case.task.allowed', { outcomes: d.allowedOutcomes.map((o) => t(`case.task.outcome.${o}` as never)).join(', ') })}</Alert>
	{:else if (s.status === 'UnderReview' || reconsidering) && !s.claimedBy}
		<Alert>{t('case.claimFirst')}</Alert>
	{/if}

	{#if action}
		<Card>
			<CardHeader icon={Gavel}>
				<CardTitle>{t('case.action.title')}</CardTitle>
				<CardDescription>{post === 'decide' ? t('case.decision.description') : action === 'rfi' ? t('case.rfi.description') : action === 'employerReview' ? t('case.employer.changedText') : t('wfc.help')}</CardDescription>
			</CardHeader>
			<CardContent>
				<form id="case-action" method="POST" action={`?/${post}`} class="grid gap-4">
					<fieldset>
						<legend class="mb-2 text-sm font-medium">{t('case.action.choose')}</legend>
						<div class="flex flex-wrap gap-2">
							{#each available as a (a)}
								<label class="flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2 text-sm has-[:checked]:border-primary has-[:checked]:bg-primary/5">
									<input type="radio" name="caseAction" value={a} checked={action === a} onchange={() => (picked = a)} />{actionLabel(a)}
								</label>
							{/each}
						</div>
					</fieldset>
					{#key action}
						<div class="grid max-w-3xl gap-3">
							{#if post === 'decide'}
								<input type="hidden" name="outcome" value={action === 'grant' ? 'Grant' : 'Refuse'} />
								<Label>{t('case.decision.reason')}<Select name="reasonCode" required>
									<option value="" disabled selected>{t('case.decision.reasonPick')}</option>
									{#each reasons as r (r.code)}<option value={r.code}>{pick(r.label, page.data.locale)}</option>{/each}
								</Select></Label>
								<Label>{t('case.decision.internalNote')}<Textarea name="reasonText" required={action === 'refuse'} /><span class="font-normal text-muted-foreground">{t('case.decision.internalNoteHelp')}</span></Label>
								{#if d.travellerNoteAllowed}
									<Label>{t('case.decision.travellerNote')}<Textarea name="travellerNote" maxlength={1000} /><span class="font-normal text-muted-foreground">{t('case.decision.travellerNoteHelp')}</span></Label>
								{/if}
							{:else if action === 'rfi'}
								<Label>{t('case.rfi.question')}<Textarea name="question" required /></Label>
								<Label>{t('case.rfi.days')}<Input name="days" type="number" min="1" max="30" placeholder={t('case.rfi.daysDefault')} /></Label>
								<fieldset class="grid gap-2 text-sm">
									<legend class="mb-1 font-medium">{t('case.rfi.documentsAsk')}</legend>
									{#each rfiDocuments as _, i (i)}
										<div class="grid grid-cols-[minmax(0,1fr)_auto_auto] items-center gap-2">
											<Input name="documentName" maxlength={100} bind:value={rfiDocuments[i]} placeholder={t('case.rfi.documentPlaceholder')} aria-label={t('case.rfi.documentName')} />
											<label class="flex items-center gap-1 text-xs"><input type="checkbox" name="documentRequired" value={String(i)} checked />{t('case.rfi.required')}</label>
											<Button type="button" variant="ghost" size="sm" aria-label={t('case.rfi.removeDocument')} onclick={() => (rfiDocuments = rfiDocuments.filter((_, j) => j !== i))}>×</Button>
										</div>
									{/each}
									{#if rfiDocuments.length < 10}<div><Button type="button" variant="ghost" size="sm" onclick={() => (rfiDocuments = [...rfiDocuments, ''])}>{t('case.rfi.addDocument')}</Button></div>{/if}
								</fieldset>
								{#if data.rfiForms.length}
									<Label>{t('case.rfi.formAsk')}
										<Select name="formCode">
											<option value="">{t('case.rfi.noForm')}</option>
											{#each data.rfiForms as fm (fm.code)}<option value={fm.code}>{pick(fm.name, page.data.locale) || fm.code}</option>{/each}
										</Select>
									</Label>
								{/if}
							{:else if action === 'employerReview'}
								<Label>{t('case.employer.note')}<Input name="reason" required maxlength={1000} /></Label>
							{:else}
								{#if action === 'returnToStep'}
									<Label>{t('wfc.returnTo')}<Select name="stepId" required>{#each data.workflow?.returnTargets ?? [] as target (target.stepId)}<option value={target.stepId}>{target.name ?? target.stepId} ({target.type})</option>{/each}</Select></Label>
								{/if}
								<Label>{t('wfc.reason')}<Textarea name="reason" required minlength={3} rows={2} /></Label>
							{/if}
						</div>
					{/key}
				</form>
			</CardContent>
		</Card>
	{/if}

	{#if d.decision}
		<Card>
			<CardHeader icon={Gavel}><CardTitle>{d.decision.stage === 'Reconsideration' ? t('case.decision.onReconsideration') : t('case.decision')}</CardTitle></CardHeader>
			<CardContent class="text-sm">
				<Badge variant={d.decision.outcome === 'Grant' ? 'success' : 'destructive'}>{status(d.decision.outcome)}</Badge>
				{t(d.decision.automated ? 'case.decision.automatedBy' : 'case.decision.officerBy', { name: nm(d.decision.decidedBy), when: when(d.decision.decidedAt), reason: d.decision.reasonCode })}{d.decision.reasonText ? `: ${d.decision.reasonText}` : ''}. {t('case.decision.version', { version: d.decision.productVersionNumber })}
				{#if d.decision.travellerNote}<div class="mt-1 text-muted-foreground">{t('case.decision.travellerNoteSent', { note: d.decision.travellerNote })}</div>{/if}
				{#if d.authorisation}
					<div class="mt-2">{t('case.decision.authorisation', { number: d.authorisation.authorisationNumber, status: status(d.authorisation.status), from: when(d.authorisation.validFrom), to: when(d.authorisation.validUntil) })}{#if d.authorisation.fastTrack} <Badge variant="success">{t('case.fastTrack')}</Badge>{/if}</div>
					{#if d.authorisation.border}
						{@const b = d.authorisation.border}
						<div class="mt-1 flex flex-wrap items-center gap-2">
							<span>{t('case.border')}</span>
							<Badge variant={b.state === 'Synced' ? 'success' : b.state === 'Failing' ? 'destructive' : 'secondary'}>{t(`case.border.${b.state}`)}</Badge>
							{#if b.state === 'Failing'}<span class="text-xs text-muted-foreground">{t('case.border.failing', { attempts: b.attempts, next: b.nextAttemptAt ? when(b.nextAttemptAt) : '' })}</span>{/if}
							{#if b.syncedAt}<span class="text-xs text-muted-foreground">{t('case.border.synced', { revision: b.syncedRevision ?? 0, at: when(b.syncedAt) })}</span>{/if}
						</div>
					{/if}
				{/if}
			</CardContent>
		</Card>
	{/if}

	</section>

	<section class="grid gap-6" class:hidden={!show('history')}>
	<div class="grid gap-6 lg:grid-cols-2">
		<Card>
			<CardHeader icon={Receipt}><CardTitle>{t('case.requestsAndPayment')}</CardTitle></CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#each d.informationRequests as r (r.id)}
					<div class="rounded-lg border p-3">
						<div class="flex items-start justify-between gap-2"><span class="min-w-0 font-medium" dir="auto">{r.question}</span><Badge variant="outline">{status(r.status)}</Badge></div>
						<div class="text-xs text-muted-foreground">{t('case.rfi.asked', { asked: when(r.requestedAt), due: when(r.respondBy) })}</div>
						{#if r.documents?.length}<div class="mt-1 text-xs">{t('case.rfi.documents')} {r.documents.map((x) => x.name).join(', ')}</div>{/if}
						{#if r.formName}<div class="text-xs">{t('case.rfi.form')} {r.formName}</div>{/if}
						{#if r.response}<div class="mt-1">{t('case.rfi.answer')} <span dir="auto">{r.response}</span></div>{/if}
						{#if r.answers?.length}
							<dl class="mt-2 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-xs">
								{#each r.answers as a (a.field)}<dt class="text-muted-foreground" dir="auto">{a.label}</dt><dd dir="auto">{a.value}</dd>{/each}
							</dl>
						{/if}
						{#if r.documents?.length && r.respondedAt}<div class="mt-1 text-xs text-muted-foreground">{t('case.rfi.filesInAttachments')}</div>{/if}
					</div>
				{:else}
					<div class="text-muted-foreground">{t('case.rfi.none')}</div>
				{/each}
				{#if d.payment}
					{@const pay = d.payment}
					<div>{t('case.payment')} {fmt.money(pay.amount, pay.currency)} <Badge variant="outline">{status(pay.status)}</Badge> {when(pay.completedAt)}</div>
					{#if pay.refundedAmount > 0 || pay.refundRequestedAmount > pay.refundedAmount}
						<div class="text-xs text-muted-foreground">{t('case.payment.refunds', { refunded: fmt.money(pay.refundedAmount, pay.currency), pending: fmt.money(pay.refundRequestedAmount - pay.refundedAmount, pay.currency) })}</div>
					{/if}
					{#if canRefund}
						<FormDialog bind:open={refunding} title={t('case.payment.refund')} description={s.applicationNumber} action="?/refund" submitLabel={t('case.payment.refund')} cancelLabel={t('ui.cancel')}>
							<Label>{t('case.payment.amount')}<Input name="amount" type="number" min="0.01" step="0.01" max={pay.amount - pay.refundRequestedAmount} required /></Label>
							<Label>{t('common.reasonAudited')}<Textarea name="reason" required rows={3} /></Label>
						</FormDialog>
					{/if}
				{/if}
			</CardContent>
		</Card>
		<Card>
			<CardHeader icon={History}><CardTitle>{t('case.history')}</CardTitle><CardDescription>{t('case.history.description')}</CardDescription></CardHeader>
			<CardContent class="grid gap-1.5 text-xs break-words">
				{#each d.events as e (e.occurredAt + e.to)}
					<div><span class="text-muted-foreground">{when(e.occurredAt)}</span> {e.from ? t('case.history.change', { from: status(e.from), to: status(e.to) }) : status(e.to)} {t('case.history.by', { actor: nm(e.actor) })}{e.reason ? ` (${e.reason})` : ''}</div>
				{/each}
				<div class="mt-2 font-medium">{t('case.workflow')}</div>
				{#each d.waits ?? [] as w (w.stepId + w.createdAt)}
					<div class="rounded-md border p-2">
						<span class="font-mono">{w.stepId}</span>:
						{w.kind === 'Timer' ? t('case.wait.timer', { due: w.dueAt ? when(w.dueAt) : '' }) : t('case.wait.event', { event: w.eventName ?? '' })}
						{#if w.kind === 'Event' && w.dueAt}{t('case.wait.timeout', { due: when(w.dueAt) })}{/if}
						{#if w.kind === 'Event' && w.eventName !== 'paymentConfirmed'}
							<form method="POST" action="?/signal" class="mt-1 inline">
								<input type="hidden" name="event" value={w.eventName} />
								<Button type="submit" size="sm" variant="outline">{t('case.wait.signal')}</Button>
							</form>
						{/if}
					</div>
				{/each}
				{#each d.workflowLog as step (step.occurredAt + step.stepId)}
					<div><span class="text-muted-foreground">{when(step.occurredAt)}</span> <span class="font-mono">{step.stepId}</span> ({step.stepType}): {step.outcome}{step.detail ? `, ${step.detail}` : ''}</div>
				{/each}
			</CardContent>
		</Card>
	</div>

	<!-- OP item 13: requests to other countries live on the Country requests page; the case links to them. -->
	<a class="inline-flex items-center gap-2 text-sm font-medium text-primary underline-offset-4 hover:underline" href={`/cross-border?application=${encodeURIComponent(s.applicationNumber)}`}>
		<ArrowLeftRight class="size-4" />{t('case.countryRequests', { count: data.crossBorder.length })}
	</a>
	</section>

	{#if action || canClaim || canRelease || canReassign || canHold || canRefund}
		<div class="sticky bottom-3 z-10 flex flex-wrap items-center gap-2 rounded-xl border bg-background/90 p-3 backdrop-blur" role="group" aria-label={t('ui.actions')}>
			{#if canClaim}<form method="POST" action="?/claim"><Button type="submit">{t('case.claim')}</Button></form>{/if}
			{#if action}
				{#if show('decision')}
					<Button type="submit" form="case-action" variant={action === 'terminate' ? 'destructive' : canClaim ? 'outline' : 'default'}>{sendLabel}</Button>
				{:else}
					<Button type="button" variant={canClaim ? 'outline' : 'default'} onclick={() => (tab = 'decision')}>{t('case.action.title')}</Button>
				{/if}
			{/if}
			<div class="ms-auto flex flex-wrap items-center gap-2">
				{#if canRelease}<Button variant="outline" onclick={() => (releasing = true)}>{t('case.release')}</Button>{/if}
				{#if canReassign}<Button variant="outline" onclick={() => (reassigning = true)}>{t('case.reassign')}</Button>{/if}
				{#if canRefund}<Button variant="outline" onclick={() => (refunding = true)}>{t('case.payment.refund')}</Button>{/if}
				{#if canHold}<Button variant="outline" onclick={() => (holding = true)}>{d.retention?.legalHold ? t('case.hold.lift') : t('case.hold.place')}</Button>{/if}
			</div>
		</div>
	{/if}
</div>

<FormDialog bind:open={holding} title={d.retention?.legalHold ? t('case.hold.lift') : t('case.hold.place')} description={s.applicationNumber} action="?/legalHold" hidden={{ hold: String(!d.retention?.legalHold) }} submitLabel={d.retention?.legalHold ? t('case.hold.lift') : t('case.hold.place')} cancelLabel={t('ui.cancel')}>
	<Label>{d.retention?.legalHold ? t('case.hold.liftReason') : t('case.hold.placeReason')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>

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
