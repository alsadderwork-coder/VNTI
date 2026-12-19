<script lang="ts">
	import { ArrowLeftRight, ClipboardCheck, FileText, Gavel, History, MessageCircleQuestion, Plane, Receipt, UserRound, Waypoints, FolderCheck } from '@lucide/svelte';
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
	import { dimensions, statusVariant } from '#lib/index.js';
	import { crossBorderScopes } from '#lib/types.js';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { pick } from '@vnti/ui/content-languages';
	import { P, can } from '#lib/permissions.js';
	import type { PageProps } from './$types';

	const riskVariant = (level: string) => (level === 'low' ? 'success' : level === 'medium' ? 'warning' : 'destructive');

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status, scope } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const d = $derived(data.detail);
	const s = $derived(d.summary);
	const latestRound = $derived(Math.max(0, ...d.findings.map((f) => f.round)));
	const findings = $derived(d.findings.filter((f) => f.round === latestRound));
	const reconsidering = $derived(s.status === 'UnderReconsideration');
	const allows = (outcome: string) => !d.allowedOutcomes || d.allowedOutcomes.includes(outcome);
	// ADR-063 (walkthrough item 13): the officer picks a reason from the country's list for the chosen outcome.
	let outcome = $state<'Grant' | 'Refuse'>('Grant');
	$effect(() => {
		if (!allows('grant')) outcome = 'Refuse';
	});
	const reasons = $derived((d.decisionReasons ?? []).filter((r) => r.outcome === (outcome === 'Grant' ? 'grant' : 'refuse')));
	const chipVariant = (value: string | undefined) => (value === 'Verified' ? 'success' : value === 'Failed' ? 'destructive' : 'warning') as never;
	const dataMatch = $derived(d.package?.evidence.find((e) => e.kind === 'DocumentDataMatch'));
	// ADR-063 (walkthrough items 7 and 9): the home service's clone check, and whether the data match came from a printed MRZ only.
	const authenticity = $derived(d.package?.evidence.find((e) => e.kind === 'ChipAuthenticity'));
	const printedOnly = $derived(!!dataMatch?.method?.startsWith('printed MRZ'));
	const decidable = $derived((s.status === 'UnderReview' || reconsidering) && s.claimedBy === data.me);
	// Actions on the case that ask for a reason, each in a dialog.
	let holding = $state(false);
	let refunding = $state(false);
	let resolving = $state<(typeof d.screeningHits)[number] | null>(null);
	const scopes = (values: string[]) => values.map(scope).join(t('common.listSeparator'));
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
			{#if s.claimedBy}<Badge variant="secondary">{s.claimedBy === data.me ? t('case.claimedByYou') : t('case.claimedBy', { name: s.claimedBy })}</Badge>{/if}
		{/snippet}
		{#snippet actions()}
			{#if can(data.account, P.authorisationsManage) && !d.retention?.contentRedactedAt}<Button variant="outline" onclick={() => (holding = true)}>{d.retention?.legalHold ? t('case.hold.lift') : t('case.hold.place')}</Button>{/if}
			{#if s.openTaskId && !s.claimedBy}<form method="POST" action="?/claim"><Button type="submit" class="w-full">{t('case.claim')}</Button></form>{/if}
		{/snippet}
	</PageHeader>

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
						{#if d.submission.waitingDestinations.length}
							<p class="text-sm text-muted-foreground">{t('case.submission.waiting', { countries: d.submission.waitingDestinations.map((w) => `${w.country} (${w.productCode})`).join(', ') })}</p>
						{/if}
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

	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if s.openTaskStep === 'employer-change'}
		<Alert title={t('case.employer.changed')}>
			<p class="text-sm">{t('case.employer.changedText')}</p>
			{#if d.package?.employer}<p class="mt-1 text-sm font-medium">{d.package.employer.organisation} · {d.package.employer.role} · {d.package.employer.country}</p>{:else}<p class="mt-1 text-sm">{t('case.employer.removed')}</p>{/if}
			<form method="POST" action="?/employerReview" class="mt-3 grid items-end gap-3 sm:grid-cols-[minmax(0,28rem)_auto] sm:justify-start">
				<Label>{t('case.employer.note')}<Input name="reason" required maxlength={1000} /></Label>
				<Button type="submit">{t('case.employer.complete')}</Button>
			</form>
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
					<div>{d.package.employer.organisation} · {d.package.employer.role} · {d.package.employer.country}{d.package.employer.registrationNumber ? ` · ${d.package.employer.registrationNumber}` : ''} <span class="text-xs text-muted-foreground">{t('case.selfDeclared')}</span></div>
				{/if}
				{#if d.package?.contact}
					<div class="text-muted-foreground">{t('case.contact')}</div>
					<div>{[d.package.contact.addressLine1, d.package.contact.addressLine2, d.package.contact.city, d.package.contact.region, d.package.contact.postalCode, d.package.contact.country].filter(Boolean).join(', ')} · <span dir="ltr">{d.package.contact.phone}</span> <span class="text-xs text-muted-foreground">{t('case.selfDeclared')}</span></div>
				{/if}
				{#if d.package?.homeAttestation}
					<div class="text-muted-foreground">{t('case.homeAttestation')}</div>
					<div>{t('case.homeAttestation.from', { country: d.package.homeAttestation.issuingCountry })}</div>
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
							{#if h.status === 'Unresolved'}
								<div class="mt-1"><Button size="sm" variant="outline" onclick={() => (resolving = h)}>{t('case.hits.resolve')}</Button></div>
							{:else}
								<div class="text-xs text-muted-foreground">{t('case.hits.resolvedBy', { name: h.resolvedBy ?? '', resolution: h.resolution ?? '' })}</div>
							{/if}
						</div>
					{/each}
				{/if}
			</CardContent>
		</Card>
	</div>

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
							<div class="flex items-start justify-between gap-2"><span class="min-w-0 font-mono text-xs break-words">{f.ruleId}</span><Badge variant={statusVariant(f.outcome) as never}>{status(f.outcome)}</Badge></div>
							<div class="text-xs text-muted-foreground">{f.explanation}</div>
						</div>
					{:else}
						<div class="text-xs text-muted-foreground">{t('case.findings.none')}</div>
					{/each}
				</div>
			{/each}
		</CardContent>
	</Card>

	{#if reconsidering}
		<Alert title={t('case.reconsideration.title')}>{t('case.reconsideration.text')}</Alert>
	{/if}

	{#if data.workflow && (data.workflow.returnTargets.length || data.workflow.canTerminate)}
		<Card>
			<CardHeader icon={Waypoints}><CardTitle>{t('wfc.title')}</CardTitle><CardDescription>{t('wfc.help')}</CardDescription></CardHeader>
			<CardContent class="grid gap-6 lg:grid-cols-2">
				{#if data.workflow.returnTargets.length}
					<form method="POST" action="?/returnToStep" class="grid gap-3">
						<Label>{t('wfc.returnTo')}<Select name="stepId" required>{#each data.workflow.returnTargets as target (target.stepId)}<option value={target.stepId}>{target.name ?? target.stepId} ({target.type})</option>{/each}</Select></Label>
						<Label>{t('wfc.reason')}<Textarea name="reason" required minlength={3} rows={2} /></Label>
						<div><Button type="submit" variant="outline">{t('wfc.return')}</Button></div>
					</form>
				{/if}
				{#if data.workflow.canTerminate}
					<form method="POST" action="?/terminate" class="grid gap-3">
						<Label>{t('wfc.reason')}<Textarea name="reason" required minlength={3} rows={2} /></Label>
						<div><Button type="submit" variant="destructive">{t('wfc.terminate')}</Button></div>
					</form>
				{/if}
			</CardContent>
		</Card>
	{/if}

	{#if decidable}
		{#if d.taskDueAt}
			<Alert title={t('case.task.due', { when: when(d.taskDueAt) })}>{d.allowedOutcomes ? t('case.task.allowed', { outcomes: d.allowedOutcomes.map((o) => t(`case.task.outcome.${o}` as never)).join(', ') }) : ''}</Alert>
		{:else if d.allowedOutcomes}
			<Alert>{t('case.task.allowed', { outcomes: d.allowedOutcomes.map((o) => t(`case.task.outcome.${o}` as never)).join(', ') })}</Alert>
		{/if}
		<div class="grid gap-6 lg:grid-cols-2">
			{#if allows('grant') || allows('refuse')}
			<Card>
				<CardHeader icon={Gavel}><CardTitle>{t('case.decision')}</CardTitle><CardDescription>{t('case.decision.description')}</CardDescription></CardHeader>
				<CardContent>
					<form method="POST" action="?/decide" class="grid gap-3">
						<Label>{t('case.decision.outcome')}<Select name="outcome" required bind:value={outcome}>{#if allows('grant')}<option value="Grant">{t('case.decision.grant')}</option>{/if}{#if allows('refuse')}<option value="Refuse">{t('case.decision.refuse')}</option>{/if}</Select></Label>
						<Label>{t('case.decision.reason')}<Select name="reasonCode" required>
							<option value="" disabled selected>{t('case.decision.reasonPick')}</option>
							{#each reasons as r (r.code)}<option value={r.code}>{pick(r.label, page.data.locale)}</option>{/each}
						</Select></Label>
						<Label>{t('case.decision.internalNote')}<Textarea name="reasonText" required={outcome === 'Refuse'} /><span class="font-normal text-muted-foreground">{t('case.decision.internalNoteHelp')}</span></Label>
						{#if d.travellerNoteAllowed}
							<Label>{t('case.decision.travellerNote')}<Textarea name="travellerNote" maxlength={1000} /><span class="font-normal text-muted-foreground">{t('case.decision.travellerNoteHelp')}</span></Label>
						{/if}
						<div><Button type="submit">{t('case.decision.record')}</Button></div>
					</form>
				</CardContent>
			</Card>
			{/if}
			{#if allows('requestInformation')}
			<Card>
				<CardHeader icon={MessageCircleQuestion}><CardTitle>{t('case.rfi')}</CardTitle><CardDescription>{t('case.rfi.description')}</CardDescription></CardHeader>
				<CardContent>
					<form method="POST" action="?/rfi" class="grid gap-3">
						<Label>{t('case.rfi.question')}<Textarea name="question" required /></Label>
						<Label>{t('case.rfi.days')}<Input name="days" type="number" min="1" max="30" placeholder={t('case.rfi.daysDefault')} /></Label>
						<div><Button type="submit" variant="outline">{t('case.rfi.send')}</Button></div>
					</form>
				</CardContent>
			</Card>
			{/if}
		</div>
	{:else if (s.status === 'UnderReview' || reconsidering) && !s.claimedBy}
		<Alert>{t('case.claimFirst')}</Alert>
	{/if}

	{#if d.decision}
		<Card>
			<CardHeader icon={Gavel}><CardTitle>{d.decision.stage === 'Reconsideration' ? t('case.decision.onReconsideration') : t('case.decision')}</CardTitle></CardHeader>
			<CardContent class="text-sm">
				<Badge variant={d.decision.outcome === 'Grant' ? 'success' : 'destructive'}>{status(d.decision.outcome)}</Badge>
				{t(d.decision.automated ? 'case.decision.automatedBy' : 'case.decision.officerBy', { name: d.decision.decidedBy, when: when(d.decision.decidedAt), reason: d.decision.reasonCode })}{d.decision.reasonText ? `: ${d.decision.reasonText}` : ''}. {t('case.decision.version', { version: d.decision.productVersionNumber })}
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

	<div class="grid gap-6 lg:grid-cols-2">
		<Card>
			<CardHeader icon={Receipt}><CardTitle>{t('case.requestsAndPayment')}</CardTitle></CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#each d.informationRequests as r (r.id)}
					<div class="rounded-lg border p-3">
						<div class="flex items-start justify-between gap-2"><span class="min-w-0 font-medium" dir="auto">{r.question}</span><Badge variant="outline">{status(r.status)}</Badge></div>
						<div class="text-xs text-muted-foreground">{t('case.rfi.asked', { asked: when(r.requestedAt), due: when(r.respondBy) })}</div>
						{#if r.response}<div class="mt-1">{t('case.rfi.answer')} <span dir="auto">{r.response}</span></div>{/if}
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
					{#if can(data.account, P.paymentsRefund) && (pay.status === 'Paid' || pay.status === 'PartiallyRefunded') && pay.refundRequestedAmount < pay.amount}
						<div class="border-t pt-3"><Button variant="outline" onclick={() => (refunding = true)}>{t('case.payment.refund')}</Button></div>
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
					<div><span class="text-muted-foreground">{when(e.occurredAt)}</span> {e.from ? t('case.history.change', { from: status(e.from), to: status(e.to) }) : status(e.to)} {t('case.history.by', { actor: e.actor })}{e.reason ? ` (${e.reason})` : ''}</div>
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

	<Card>
		<CardHeader icon={ArrowLeftRight}>
			<CardTitle>{t('case.ask')}</CardTitle>
			<CardDescription>{t('case.ask.description')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4 text-sm">
			{#each data.crossBorder as r (r.id)}
				<div class="rounded-lg border p-4">
					<div class="flex flex-wrap items-center justify-between gap-2">
						<span class="font-medium">{t('case.ask.to', { country: r.counterpartCountry, scopes: scopes(r.scope) })}</span>
						<Badge variant={(r.status === 'Released' ? 'success' : r.status === 'Pending' ? 'default' : 'warning') as never}>{status(r.status)}</Badge>
					</div>
					<div class="text-xs text-muted-foreground">{t('case.ask.meta', { purpose: r.purpose, basis: r.legalBasis, asked: when(r.requestedAt) })}{r.decidedAt ? ` ${t('case.ask.answered', { when: when(r.decidedAt) })}` : ''}</div>
					{#if r.decisionNote}<div class="mt-1">{t('case.ask.note', { country: r.counterpartCountry })} <span dir="auto">{r.decisionNote}</span></div>{/if}
					{#if r.status === 'Released' && r.data}
						<div class="mt-2 text-xs text-muted-foreground">{t('case.ask.released', { scopes: scopes(r.releasedScope), country: r.counterpartCountry })}</div>
						{#if r.data.applications}
							<div class="mt-1 font-medium">{t('nav.applications')}</div>
							{#each r.data.applications as a (a.applicationNumber)}
								<div class="font-mono text-xs">{a.applicationNumber} {a.productCode}: {status(a.status)}, {t('case.received', { when: when(a.receivedAt) })}{a.decidedAt ? `, ${t('case.decided', { when: when(a.decidedAt) })}` : ''}</div>
							{:else}<div class="text-xs text-muted-foreground">{t('case.ask.noneHeld')}</div>{/each}
						{/if}
						{#if r.data.decisions}
							<div class="mt-1 font-medium">{t('case.ask.decisions')}</div>
							{#each r.data.decisions as dc (dc.applicationNumber + dc.decidedAt)}
								<div class="font-mono text-xs">{dc.applicationNumber}: {status(dc.outcome)} ({dc.reasonCode}, {status(dc.stage)}) {when(dc.decidedAt)}</div>
							{:else}<div class="text-xs text-muted-foreground">{t('case.ask.noneHeld')}</div>{/each}
						{/if}
						{#if r.data.authorisations}
							<div class="mt-1 font-medium">{t('nav.authorisations')}</div>
							{#each r.data.authorisations as au (au.authorisationNumber)}
								<div class="font-mono text-xs">{au.authorisationNumber} {au.productCode}: {status(au.status)}, {t('common.range', { from: when(au.validFrom), to: when(au.validUntil) })}</div>
							{:else}<div class="text-xs text-muted-foreground">{t('case.ask.noneHeld')}</div>{/each}
						{/if}
					{/if}
				</div>
			{:else}
				<div class="text-muted-foreground">{t('case.ask.none')}</div>
			{/each}
			<form method="POST" action="?/ask" class="grid gap-4 border-t pt-4">
				<div class="grid gap-4 sm:grid-cols-[8rem_minmax(0,1fr)]">
					<Label>{t('case.ask.country')}<Input name="sourceCountry" required maxlength={2} placeholder="JM" /></Label>
					<Label>{t('case.ask.purpose')}<Input name="purpose" required maxlength={500} placeholder={t('case.ask.purposeHint')} /></Label>
				</div>
				<Label>{t('case.ask.legalBasis')}<Input name="legalBasis" required maxlength={500} placeholder={t('case.ask.legalBasisHint')} /></Label>
				<fieldset class="flex flex-wrap gap-x-5 gap-y-3">
					<legend class="mb-2 text-sm font-medium">{t('case.ask.data')}</legend>
					{#each crossBorderScopes as sc (sc.value)}
						<label class="flex items-center gap-2"><input type="checkbox" name="scope" value={sc.value} /> {scope(sc.value)}</label>
					{/each}
				</fieldset>
				<div><Button type="submit" class="max-sm:w-full">{t('case.rfi.send')}</Button></div>
			</form>
		</CardContent>
	</Card>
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
