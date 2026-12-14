<script lang="ts">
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
	import { dimensions, label, statusVariant, when } from '#lib/index.js';
	import { crossBorderScopes, scopeLabel } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const d = $derived(data.detail);
	const s = $derived(d.summary);
	const latestRound = $derived(Math.max(0, ...d.findings.map((f) => f.round)));
	const findings = $derived(d.findings.filter((f) => f.round === latestRound));
	const reconsidering = $derived(s.status === 'UnderReconsideration');
	const decidable = $derived((s.status === 'UnderReview' || reconsidering) && s.claimedBy === data.me);
</script>

<div class="grid gap-6">
	<div class="flex flex-wrap items-start justify-between gap-4">
		<div>
			<a href="/applications" class="text-sm text-muted-foreground underline">Applications</a>
			<h1 class="font-mono text-2xl font-semibold">{s.applicationNumber}</h1>
			<p class="text-sm text-muted-foreground">{s.productCode} v{s.productVersion}{s.expedited ? ' · expedited' : ''} · received {when(s.receivedAt)}</p>
		</div>
		<div class="flex items-center gap-2">
			<Badge variant={statusVariant(s.status) as never}>{label(s.status)}</Badge>
			{#if s.openTaskId && !s.claimedBy}
				<form method="POST" action="?/claim"><Button type="submit" size="sm">Claim case</Button></form>
			{:else if s.claimedBy}
				<span class="text-xs text-muted-foreground">Claimed by {s.claimedBy === data.me ? "you" : s.claimedBy}</span>
			{/if}
		</div>
	</div>

	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if d.retention?.contentRedactedAt}
		<Alert title="Case content removed">Removed under this destination's retention policy on {when(d.retention.contentRedactedAt)}. The decision, findings and history remain.</Alert>
	{/if}
	{#if d.retention?.legalHold}
		<Alert title="Legal hold">{d.retention.legalHoldReason} The case content is kept past its retention period until the hold is lifted.</Alert>
	{/if}
	{#if data.account?.role === 'supervisor' && !d.retention?.contentRedactedAt}
		<form method="POST" action="?/legalHold" class="flex flex-wrap items-end gap-2 text-sm">
			<input type="hidden" name="hold" value={String(!d.retention?.legalHold)} />
			<Input name="reason" required placeholder={d.retention?.legalHold ? 'Why the hold is lifted' : 'Legal basis for the hold'} class="w-72" />
			<Button type="submit" size="sm" variant="outline">{d.retention?.legalHold ? 'Lift legal hold' : 'Place legal hold'}</Button>
		</form>
	{/if}

	<div class="grid gap-6 lg:grid-cols-2">
		<Card>
			<CardHeader><CardTitle>Applicant</CardTitle><CardDescription>Only the fields the traveller consented to disclose. Subject id {d.package?.subjectId}.</CardDescription></CardHeader>
			<CardContent class="grid grid-cols-2 gap-2 text-sm">
				<div class="text-muted-foreground">Name</div><div>{d.package?.applicant.givenNames} {d.package?.applicant.surname}</div>
				<div class="text-muted-foreground">Date of birth</div><div>{d.package?.applicant.dateOfBirth}</div>
				<div class="text-muted-foreground">Nationality</div><div>{d.package?.applicant.nationality}</div>
				<div class="text-muted-foreground">Document</div><div class="font-mono">{d.package?.document.documentType} {d.package?.document.issuingCountry} {d.package?.document.number}</div>
				<div class="text-muted-foreground">Expires</div><div>{d.package?.document.expiresOn}</div>
				<div class="text-muted-foreground">Chip</div><div>{label(d.package?.document.chipStatus)}</div>
				{#each d.package?.applicant.names ?? [] as n, i (i)}
					<div class="text-muted-foreground">Name ({n.script}, {n.purpose})</div>
					<div dir="auto">{n.givenNames} {n.surname}{#if n.transliterationScheme}<span class="text-xs text-muted-foreground"> ({n.transliterationScheme})</span>{/if} <span class="text-xs text-muted-foreground">self-declared</span></div>
				{/each}
				{#each d.package?.supportingDocuments ?? [] as s, i (i)}
					<div class="text-muted-foreground">Supporting document</div>
					<div class="font-mono">{s.documentType} {s.issuingCountry} {s.number} <span class="font-sans text-xs text-muted-foreground">expires {s.expiresOn}, not verified by VNTI</span></div>
				{/each}
				{#each Object.entries(d.package?.answers ?? {}) as [k, v] (k)}
					<div class="text-muted-foreground">{k}</div><div>{v}</div>
				{/each}
			</CardContent>
		</Card>

		<Card>
			<CardHeader><CardTitle>Evidence from the profile</CardTitle><CardDescription>Outcome and confidence are separate. Raw biometrics are not disclosed.</CardDescription></CardHeader>
			<CardContent>
				<table class="w-full text-sm">
					<tbody>
						{#each d.package?.evidence ?? [] as e (e.kind + e.observedAt)}
							<tr class="border-t first:border-0">
								<td class="py-1.5">{label(e.kind)}</td>
								<td><Badge variant={e.outcome === 'Passed' ? 'success' : e.outcome === 'Failed' ? 'destructive' : 'warning'}>{e.outcome}</Badge></td>
								<td class="text-xs">{e.confidence ?? ''}</td>
								<td class="text-xs text-muted-foreground">{e.provider}</td>
							</tr>
						{/each}
					</tbody>
				</table>
				{#if d.package?.financial}
					{@const f = d.package?.financial}
					<div class="mt-4 text-sm font-medium">Financial assertions</div>
					<p class="text-xs text-muted-foreground">Derived by VNTI from the traveller's {f.method === 'open-banking' ? 'bank connection (bank-verified)' : 'uploaded document (OCR: authenticity not established)'}. The document itself is not disclosed.</p>
					<div class="grid grid-cols-2 gap-x-4 gap-y-1 text-sm">
						{#if f.documentClass}<div class="text-muted-foreground">Document</div><div>{label(f.documentClass)}</div>{/if}
						{#if f.periodStart}<div class="text-muted-foreground">Period</div><div>{f.periodStart} to {f.periodEnd}</div>{/if}
						{#if f.averageBalance !== null}<div class="text-muted-foreground">Average balance</div><div>{f.averageBalance} {f.currency}</div>{/if}
						{#if f.minimumBalance !== null}<div class="text-muted-foreground">Minimum balance</div><div>{f.minimumBalance} {f.currency}</div>{/if}
						{#if f.closingBalance !== null}<div class="text-muted-foreground">Closing balance</div><div>{f.closingBalance} {f.currency}</div>{/if}
						{#if f.recurringIncome !== null}<div class="text-muted-foreground">Recurring income</div><div>{f.recurringIncome ? `yes, about ${f.monthlyIncome} a month` : 'not found'}</div>{/if}
						{#if f.minFieldConfidence !== null}<div class="text-muted-foreground">Lowest extraction confidence</div><div>{f.minFieldConfidence}</div>{/if}
						{#if f.issues}<div class="text-muted-foreground">Validation issues</div><div>{f.issues.length === 0 ? 'none' : f.issues.join(', ')}</div>{/if}
					</div>
				{/if}
				<div class="mt-4 text-sm font-medium">External checks</div>
				<table class="w-full text-sm">
					<tbody>
						{#each d.checks as c (c.checkKind + c.completedAt)}
							<tr class="border-t">
								<td class="py-1.5">{c.checkKind}</td>
								<td><Badge variant={c.status === 'Unavailable' ? 'warning' : statusVariant(c.resultCode) as never}>{c.status === 'Unavailable' ? 'Unavailable' : label(c.resultCode)}</Badge></td>
								<td class="text-xs text-muted-foreground">{c.provider} {c.reference ?? ''} {when(c.completedAt)}{#if c.detail}<div>{c.detail}</div>{/if}</td>
							</tr>
						{:else}
							<tr><td class="py-1.5 text-muted-foreground">None yet.</td></tr>
						{/each}
					</tbody>
				</table>
				{#if d.screeningHits.length}
					<div class="mt-4 text-sm font-medium">Screening hits</div>
					<p class="text-xs text-muted-foreground">Source details are for officers only and are never shown to the traveller. Commercial data is supplemental: it can raise a review, never a match on its own.</p>
					{#each d.screeningHits as h (h.id)}
						<div class="mt-2 rounded-md border p-2 text-sm">
							<div class="flex flex-wrap items-center justify-between gap-2">
								<span class="font-medium">{h.source} <span class="text-xs text-muted-foreground">({h.sourceKind}, list {h.listVersion})</span></span>
								<Badge variant={(h.status === 'Unresolved' ? 'warning' : 'outline') as never}>{label(h.status)}</Badge>
							</div>
							<div class="text-xs">{label(h.matchType)}, confidence {h.confidence.toFixed(2)}, {when(h.observedAt)}</div>
							<div class="font-mono text-xs">{h.matchAttributes}</div>
							{#if h.status === 'Unresolved'}
								<form method="POST" action="?/resolveHit" class="mt-2 flex flex-wrap gap-2">
									<input type="hidden" name="hitId" value={h.id} />
									<Select name="resolution" class="w-44">
										<option value="FalsePositive">False positive</option>
										<option value="Confirmed">Confirmed</option>
										<option value="Stale">Stale record</option>
									</Select>
									<Input name="reason" required placeholder="Reason (audited)" class="flex-1" />
									<Button type="submit" size="sm">Resolve</Button>
								</form>
							{:else}
								<div class="text-xs text-muted-foreground">Resolved by {h.resolvedBy}: {h.resolution}</div>
							{/if}
						</div>
					{/each}
				{/if}
			</CardContent>
		</Card>
	</div>

	<Card>
		<CardHeader>
			<CardTitle>Findings by dimension</CardTitle>
			<CardDescription>Per-rule outcomes from product version {s.productVersion}{latestRound > 1 ? `, assessment round ${latestRound}` : ''}. There is no overall score.</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
			{#each dimensions as dim (dim)}
				{@const items = findings.filter((f) => f.dimension === dim)}
				<div class="rounded-md border p-3">
					<div class="mb-2 text-sm font-medium">{label(dim)}</div>
					{#each items as f (f.ruleId)}
						<div class="mb-2 text-sm">
							<div class="flex items-center justify-between gap-2"><span class="font-mono text-xs">{f.ruleId}</span><Badge variant={statusVariant(f.outcome) as never}>{label(f.outcome)}</Badge></div>
							<div class="text-xs text-muted-foreground">{f.explanation}</div>
						</div>
					{:else}
						<div class="text-xs text-muted-foreground">No rules for this dimension.</div>
					{/each}
				</div>
			{/each}
		</CardContent>
	</Card>

	{#if reconsidering}
		<Alert title="Reconsideration requested">The traveller asked for this refusal to be reconsidered; their grounds are in the history below. A supervisor who did not make the first decision decides.</Alert>
	{/if}

	{#if decidable}
		<div class="grid gap-6 lg:grid-cols-2">
			<Card>
				<CardHeader><CardTitle>Decision</CardTitle><CardDescription>Recorded with your reason and the product version. A grant issues a signed authorisation.</CardDescription></CardHeader>
				<CardContent>
					<form method="POST" action="?/decide" class="grid gap-3">
						<Label>Outcome<Select name="outcome" required><option value="Grant">Grant</option><option value="Refuse">Refuse</option></Select></Label>
						<Label>Reason code<Input name="reasonCode" required placeholder="e.g. criteria-met, screening-match" /></Label>
						<Label>Explanation (shown to the traveller on refusal)<Textarea name="reasonText" /></Label>
						<div><Button type="submit">Record decision</Button></div>
					</form>
				</CardContent>
			</Card>
			<Card>
				<CardHeader><CardTitle>Request information</CardTitle><CardDescription>The case pauses until the traveller answers; then it is reassessed.</CardDescription></CardHeader>
				<CardContent>
					<form method="POST" action="?/rfi" class="grid gap-3">
						<Label>Question<Textarea name="question" required /></Label>
						<Label>Days to respond<Input name="days" type="number" min="1" max="30" value="7" /></Label>
						<div><Button type="submit" variant="outline">Send request</Button></div>
					</form>
				</CardContent>
			</Card>
		</div>
	{:else if (s.status === 'UnderReview' || reconsidering) && !s.claimedBy}
		<Alert>Claim the case to decide or request information.</Alert>
	{/if}

	{#if d.decision}
		<Card>
			<CardHeader><CardTitle>{d.decision.stage === 'Reconsideration' ? 'Decision on reconsideration' : 'Decision'}</CardTitle></CardHeader>
			<CardContent class="text-sm">
				<Badge variant={d.decision.outcome === 'Grant' ? 'success' : 'destructive'}>{d.decision.outcome}</Badge>
				{d.decision.automated ? 'Automated' : 'Officer'} decision by {d.decision.decidedBy} on {when(d.decision.decidedAt)}, reason {d.decision.reasonCode}{d.decision.reasonText ? `: ${d.decision.reasonText}` : ''}. Product version {d.decision.productVersionNumber}.
				{#if d.authorisation}
					<div class="mt-2">Authorisation <span class="font-mono">{d.authorisation.authorisationNumber}</span>, {label(d.authorisation.status)}, valid {when(d.authorisation.validFrom)} to {when(d.authorisation.validUntil)}.</div>
				{/if}
			</CardContent>
		</Card>
	{/if}

	<div class="grid gap-6 lg:grid-cols-2">
		<Card>
			<CardHeader><CardTitle>Information requests and payment</CardTitle></CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#each d.informationRequests as r (r.id)}
					<div class="rounded-md border p-2">
						<div class="flex justify-between"><span class="font-medium">{r.question}</span><Badge variant="outline">{r.status}</Badge></div>
						<div class="text-xs text-muted-foreground">Asked {when(r.requestedAt)}, due {when(r.respondBy)}</div>
						{#if r.response}<div class="mt-1">Answer: {r.response}</div>{/if}
					</div>
				{:else}
					<div class="text-muted-foreground">No information requests.</div>
				{/each}
				{#if d.payment}
					<div>Payment: {d.payment.amount.toFixed(2)} {d.payment.currency}, <Badge variant="outline">{d.payment.status}</Badge> {when(d.payment.completedAt)}</div>
				{/if}
			</CardContent>
		</Card>
		<Card>
			<CardHeader><CardTitle>History</CardTitle><CardDescription>Status events and workflow steps.</CardDescription></CardHeader>
			<CardContent class="grid gap-1 text-xs">
				{#each d.events as e (e.occurredAt + e.to)}
					<div><span class="text-muted-foreground">{when(e.occurredAt)}</span> {e.from ? `${label(e.from)} → ` : ''}{label(e.to)} by {e.actor}{e.reason ? ` (${e.reason})` : ''}</div>
				{/each}
				<div class="mt-2 font-medium">Workflow</div>
				{#each d.workflowLog as step (step.occurredAt + step.stepId)}
					<div><span class="text-muted-foreground">{when(step.occurredAt)}</span> <span class="font-mono">{step.stepId}</span> ({step.stepType}): {step.outcome}{step.detail ? `, ${step.detail}` : ''}</div>
				{/each}
			</CardContent>
		</Card>
	</div>

	<Card>
		<CardHeader>
			<CardTitle>Ask another participating country</CardTitle>
			<CardDescription>
				A request names its purpose, legal basis and the data asked for. The other country decides under its own law and returns only what it allows, signed by its node. Biometric templates, financial documents and full national records are never available.
			</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4 text-sm">
			{#each data.crossBorder as r (r.id)}
				<div class="rounded-md border p-3">
					<div class="flex flex-wrap items-center justify-between gap-2">
						<span class="font-medium">To {r.counterpartCountry}: {r.scope.map(scopeLabel).join(', ')}</span>
						<Badge variant={(r.status === 'Released' ? 'success' : r.status === 'Pending' ? 'default' : 'warning') as never}>{label(r.status)}</Badge>
					</div>
					<div class="text-xs text-muted-foreground">Purpose: {r.purpose}. Legal basis: {r.legalBasis}. Asked {when(r.requestedAt)}{r.decidedAt ? `, answered ${when(r.decidedAt)}` : ''}.</div>
					{#if r.decisionNote}<div class="mt-1">Note from {r.counterpartCountry}: {r.decisionNote}</div>{/if}
					{#if r.status === 'Released' && r.data}
						<div class="mt-2 text-xs text-muted-foreground">Released: {r.releasedScope.map(scopeLabel).join(', ')}. Signature verified against {r.counterpartCountry}'s node key.</div>
						{#if r.data.applications}
							<div class="mt-1 font-medium">Applications</div>
							{#each r.data.applications as a (a.applicationNumber)}
								<div class="font-mono text-xs">{a.applicationNumber} {a.productCode}: {label(a.status)}, received {when(a.receivedAt)}{a.decidedAt ? `, decided ${when(a.decidedAt)}` : ''}</div>
							{:else}<div class="text-xs text-muted-foreground">None held.</div>{/each}
						{/if}
						{#if r.data.decisions}
							<div class="mt-1 font-medium">Decisions</div>
							{#each r.data.decisions as dc (dc.applicationNumber + dc.decidedAt)}
								<div class="font-mono text-xs">{dc.applicationNumber}: {dc.outcome} ({dc.reasonCode}, {label(dc.stage)}) {when(dc.decidedAt)}</div>
							{:else}<div class="text-xs text-muted-foreground">None held.</div>{/each}
						{/if}
						{#if r.data.authorisations}
							<div class="mt-1 font-medium">Authorisations</div>
							{#each r.data.authorisations as au (au.authorisationNumber)}
								<div class="font-mono text-xs">{au.authorisationNumber} {au.productCode}: {label(au.status)}, valid {when(au.validFrom)} to {when(au.validUntil)}</div>
							{:else}<div class="text-xs text-muted-foreground">None held.</div>{/each}
						{/if}
					{/if}
				</div>
			{:else}
				<div class="text-muted-foreground">No requests to other countries for this application.</div>
			{/each}
			<form method="POST" action="?/ask" class="grid gap-3 border-t pt-4">
				<div class="grid gap-3 sm:grid-cols-[8rem_1fr]">
					<div class="grid gap-1"><Label for="sourceCountry">Country</Label><Input id="sourceCountry" name="sourceCountry" required maxlength={2} placeholder="SA" /></div>
					<div class="grid gap-1"><Label for="purpose">Purpose</Label><Input id="purpose" name="purpose" required maxlength={500} placeholder="Assess the applicant's travel history for this application" /></div>
				</div>
				<div class="grid gap-1"><Label for="legalBasis">Legal basis</Label><Input id="legalBasis" name="legalBasis" required maxlength={500} placeholder="Agreement or law that permits the request" /></div>
				<fieldset class="flex flex-wrap gap-4">
					<legend class="mb-1 text-sm font-medium">Data requested</legend>
					{#each crossBorderScopes as sc (sc.value)}
						<label class="flex items-center gap-2"><input type="checkbox" name="scope" value={sc.value} /> {sc.label}</label>
					{/each}
				</fieldset>
				<div><Button type="submit" size="sm">Send request</Button></div>
			</form>
		</CardContent>
	</Card>
</div>
