<!-- ADR-093: one trip: the person and the passport, the travel, fines in this country, the checks and what changed since the approval. -->
<script lang="ts">
	import { ArrowLeft, BadgeCheck, Banknote, Check, CircleX, Clock, FolderOpen, GitCompare, Hand, History, Plane, ReceiptText, ShieldCheck, TicketsPlane, TriangleAlert } from '@lucide/svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { page } from '$app/state';
	import ApprovalActions from '#lib/cases/ApprovalActions.svelte';
	import ClaimWatch from '#lib/cases/ClaimWatch.svelte';
	import { tripReason, tripVariant } from '#lib/cases/trips.js';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { TravelRecord } from '#lib/types.js';
	import CasePhoto from '../../applications/[id]/CasePhoto.svelte';
	import CaseCard from '../../applications/[id]/case/CaseCard.svelte';
	import Field from '../../applications/[id]/case/Field.svelte';
	import Row from '../../applications/[id]/case/Row.svelte';
	import { duration, twoLetter } from '../../applications/[id]/case/logic.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status, country } = $derived(i18n(page.data.locale));
	const p = $derived(data.page);
	const trip = $derived(p.trip);
	const who = $derived(p.traveller);
	const mine = $derived(p.claim.state === 'mine');
	const waiting = $derived(p.state === 'NeedsOfficer');
	const home = $derived(country(page.data.country));
	const fileOf = (id: string) => `/applications/${p.applicationId}/attachments/${id}`;
	const checkName = (kind: string) => {
		const key = `case.check.${kind}`;
		const text = t(key as never);
		return text === key ? kind : text;
	};
	const list = (values: string[]) => values.join(t('common.listSeparator'));
	const findings = $derived(trip.reasons.map((r) => tripReason(r, t)));
	const entered = $derived(p.travel.some((r) => r.kind === 'entered'));
	const left = $derived(p.travel.some((r) => r.kind === 'left'));
	const right = $derived(p.entryRights[0]);
	// Declared, face, entry right (only when this country asks for one), clearance, then what the border recorded.
	const steps = $derived([
		{ name: 'declared', state: 'done' },
		{ name: 'face', state: trip.identityRechecked ? 'done' : 'next' },
		...(right ? [{ name: 'entryRight', state: right.status === 'Issued' || right.status === 'Active' ? 'done' : 'next' }] : []),
		{ name: 'clearance', state: p.state === 'Clear' ? 'done' : waiting ? 'attention' : p.state === 'ActionNeeded' || p.state === 'PassportChanged' ? 'bad' : 'next' },
		{ name: 'entered', state: entered ? 'done' : 'next' },
		{ name: 'left', state: left ? 'done' : 'next' }
	]);
	const airline = $derived(p.travel.filter((r) => r.kind !== 'entered' && r.kind !== 'left'));
	const plain = (value: string | null | undefined) => (value ?? '').replace(/[^0-9a-z]/gi, '').toUpperCase();
	const compare = (r: TravelRecord) => (r.kind === 'noShow' || r.kind === 'cancelled' ? null : r.flight && trip.serviceNumber && plain(r.flight) !== plain(trip.serviceNumber) && plain(r.flight) !== plain(`${trip.carrier ?? ''}${trip.serviceNumber}`) ? false : r.day <= trip.arrivalDate);
	const has = (code: string) => p.recordProblems.includes(code);
	const record = $derived([
		{ name: 'active', ok: p.approval?.status === 'Active', note: p.approval?.number ?? '' },
		{ name: 'valid', ok: !!p.approval && !has('not-yet-valid') && !has('expires-before-arrival'), note: p.approval ? t('trip.until', { date: f.date(p.approval.validUntil) }) : '' },
		{ name: 'entries', ok: !has('entries-used'), note: p.maxEntries === null ? t('case.travel.entries', { used: p.entriesUsed }) : t('case.travel.entriesOf', { used: p.entriesUsed, max: p.maxEntries }) },
		...(trip.stayDays && p.maxStayDays ? [{ name: 'stay', ok: !has('stay-too-long'), note: t('trip.stayOf', { days: trip.stayDays, max: p.maxStayDays }) }] : [])
	]);
	const passportOk = $derived(who?.passportExpiresOn ? who.passportExpiresOn >= trip.arrivalDate : null);
	const untilArrival = $derived(new Date(trip.departureAt ?? `${trip.arrivalDate}T00:00:00Z`).getTime() - Date.now());
	const move = (r: TravelRecord) => `${t(`case.travel.${r.kind}`)} ${f.dateTime(r.at)}${r.place ? `, ${r.place}` : ''}`;
	let deciding = $state<'clear' | 'action' | null>(null);
</script>

<div class="@container grid grid-cols-[minmax(0,1fr)] gap-4">
	<div class="flex flex-wrap gap-4">
		<header class="flex min-w-0 flex-[1.6_1_40rem] items-center gap-3 rounded-xl border bg-card px-4 py-3 shadow-soft">
			<a href="/trips" aria-label={t('nav.trips')} title={t('nav.trips')} class="inline-flex size-9 shrink-0 items-center justify-center rounded-lg border text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"><ArrowLeft class="size-4 rtl:rotate-180" /></a>
			<span class="hidden size-9 shrink-0 items-center justify-center rounded-xl bg-brand-navy text-white sm:flex dark:text-background" aria-hidden="true"><Plane class="size-5" /></span>
			<div class="flex min-w-0 flex-1 flex-wrap items-center justify-between gap-x-5 gap-y-2">
				<div class="min-w-0"><h1 class="text-lg leading-tight font-semibold">{t('trip.title', { country: home })}</h1><div class="text-xs text-muted-foreground"><bdi>{[trip.carrier, trip.serviceNumber].filter(Boolean).join(' ')}</bdi></div></div>
				<dl class="contents">
					<div><dt class="text-xs text-muted-foreground">{t('apps.status')}</dt><dd><Badge variant={tripVariant(p.state) as never}>{t(`trips.status.${p.state}` as never)}</Badge></dd></div>
					<Field label={t('trips.arrival')}>{f.date(trip.arrivalDate)}</Field>
					{#if trip.stayDays}<Field label={t('trip.stay')}>{t('trip.days', { days: trip.stayDays })}</Field>{/if}
					{#if trip.purpose}<Field label={t('trip.purpose')}>{pick(p.purpose ?? undefined, page.data.locale) || trip.purpose}</Field>{/if}
					{#if p.riskLevel}<div><dt class="text-xs text-muted-foreground">{t('case.riskLevel')}</dt><dd><Badge variant={p.riskLevel === 'low' ? 'success' : p.riskLevel === 'medium' ? 'warning' : 'destructive'}>{t(`risk.level.${p.riskLevel}` as never)}</Badge></dd></div>{/if}
					<Field label={t('trips.requested')}>{f.dateTime(trip.requestedAt)}</Field>
				</dl>
			</div>
		</header>
		<ol aria-label={t('trip.steps')} class="flex min-w-0 flex-[1_1_30rem] items-center gap-1 overflow-x-auto rounded-xl border bg-card px-3 py-3 shadow-soft">
			{#each steps as s (s.name)}
				<li class="flex min-w-16 flex-1 flex-col items-center gap-1 text-center text-xs" aria-current={s.state === 'attention' ? 'step' : undefined}>
					<span aria-hidden="true" class={['flex size-7 items-center justify-center rounded-full border-2', s.state === 'done' && 'border-success bg-success text-white dark:text-black', s.state === 'attention' && 'border-warning bg-warning-subtle text-warning', s.state === 'bad' && 'border-destructive bg-destructive/10 text-destructive', s.state === 'next' && 'border-border']}>{#if s.state === 'done'}<Check class="size-4" />{:else if s.state === 'attention'}<TriangleAlert class="size-3.5" />{:else if s.state === 'bad'}<CircleX class="size-3.5" />{/if}</span>
					<span class={[s.state === 'attention' ? 'font-semibold' : s.state === 'next' && 'text-muted-foreground']}>{t(`trip.step.${s.name}` as never)}</span>
					<span class="sr-only">{t(s.state === 'done' ? 'case.step.state.done' : s.state === 'next' ? 'case.step.state.next' : 'case.step.state.attention')}</span>
				</li>
			{/each}
		</ol>
	</div>

	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#key trip.id}<ClaimWatch applicationId={p.applicationId} claim={p.claim} auto={!data.supervisor} />{/key}
	{#if p.claim.state === 'other'}<Alert>{t('claim.other', { name: p.claim.holder?.name ?? '' })}</Alert>{/if}

	{#if waiting}
		<section class="flex items-start gap-3 rounded-xl border border-warning/40 bg-warning-subtle px-4 py-3">
			<TriangleAlert class="mt-0.5 size-5 shrink-0 text-warning" aria-hidden="true" />
			<div><p class="font-semibold">{findings.length ? t('trip.mustDecide', { reasons: list(findings) }) : t('trip.mustDecideClean')}</p><p class="text-sm">{t('trip.noDecision')}</p></div>
		</section>
	{:else if findings.length || trip.decisionNote || p.decidedBy}
		<Alert variant={p.state === 'Clear' ? 'default' : 'destructive'}>
			{#if findings.length}<p class="font-medium">{list(findings)}</p>{/if}
			{#if p.decidedBy}<p>{t('case.trips.decidedBy', { name: p.decidedBy.name })}{trip.completedAt ? `, ${f.dateTime(trip.completedAt)}` : ''}</p>{/if}
			{#if trip.decisionNote}<p dir="auto">{trip.decisionNote}</p>{/if}
		</Alert>
	{/if}

	<div class="grid grid-cols-[minmax(0,1fr)] items-start gap-4 @4xl:grid-cols-2 @7xl:grid-cols-[minmax(19rem,1fr)_minmax(0,1.25fr)_minmax(0,1.25fr)]">
		<section aria-labelledby="trip-traveller" class="min-w-0 overflow-hidden rounded-xl border bg-card shadow-soft">
			<div class="bg-brand-navy px-4 py-3 text-white dark:text-background"><div class="text-xs opacity-80">{t('trips.traveller')}</div><h2 id="trip-traveller" class="text-lg leading-tight font-semibold break-words"><bdi>{who?.fullName ?? p.applicationNumber}</bdi></h2></div>
			<div class="grid gap-4 p-4">
				{#if p.photos.length}
					<div class="grid grid-cols-2 gap-3">
						{#each [...p.photos].sort((a, b) => Number(a.kind === 'trip') - Number(b.kind === 'trip')) as photo (photo.id)}
							<figure class="grid min-w-0 gap-1 text-center text-xs text-muted-foreground"><CasePhoto href={fileOf(photo.id)} name={t(`trip.photo.${photo.kind}`)} fill /><figcaption>{t(`trip.photo.${photo.kind}`)}</figcaption></figure>
						{/each}
					</div>
				{/if}
				<div class="grid grid-cols-2 gap-3 text-sm">
					{#each ['case.samePerson', 'case.livePerson'] as const as key (key)}
						<div class="flex flex-wrap items-center justify-between gap-1 rounded-lg bg-muted px-2.5 py-2"><span class="font-medium">{t(key)}</span><Badge variant={trip.identityRechecked ? 'success' : 'warning'}>{status(trip.identityRechecked ? 'Passed' : 'NotChecked')}</Badge></div>
					{/each}
				</div>
				{#if who}
					<dl class="grid grid-cols-2 gap-3">
						<Field label={t('trip.passport')} mono><bdi dir="ltr">{who.passportNumber}</bdi></Field>
						<Field label={t('trip.issuedBy')}>{country(twoLetter(who.issuingCountry))}</Field>
						<Field label={t('apps.nationality')}>{country(twoLetter(who.nationality))}</Field>
						<Field label={t('case.dateOfBirth')}>{f.date(who.dateOfBirth)}</Field>
						<Field label={t('trip.passportExpires')}>{who.passportExpiresOn ? f.date(who.passportExpiresOn) : t('trip.notKnown')}</Field>
						<div><dt class="text-xs text-muted-foreground">{t('trip.onArrival')}</dt><dd><Badge variant={passportOk === null ? 'secondary' : passportOk ? 'success' : 'destructive'}>{t(passportOk === null ? 'trip.notKnown' : passportOk ? 'trip.stillValid' : 'trip.expired')}</Badge></dd></div>
					</dl>
				{/if}
				{#if trip.passportConfirmedAt}<p class="flex items-start gap-2 text-sm"><Check class="mt-0.5 size-4 shrink-0 text-success" aria-hidden="true" />{t('trip.passportConfirmed', { when: f.dateTime(trip.passportConfirmedAt) })}</p>{/if}
			</div>
		</section>

		<div class="grid min-w-0 gap-4">
			<CaseCard icon={Banknote} title={t('trip.fines')} description={trip.fines?.checkedAt ? t('trip.fines.asked', { when: f.dateTime(trip.fines.checkedAt) }) : undefined}>
				{#if !trip.fines}<p class="text-sm text-muted-foreground">{t('trip.fines.off')}</p>
				{:else}
					<ul><Row title={trip.fines.result === 'unpaid' ? (trip.fines.amount !== null && trip.fines.currency ? f.money(trip.fines.amount, trip.fines.currency) : t('trip.fines.unpaid')) : t(`trip.fines.${trip.fines.result}`)} note={trip.fines.reference ? t('trip.reference', { reference: trip.fines.reference }) : trip.fines.result === 'not-checked' ? t('trip.fines.notCheckedHelp') : undefined}><Badge variant={trip.fines.result === 'none' ? 'success' : trip.fines.result === 'unpaid' ? 'destructive' : 'secondary'}>{t(`trip.fines.badge.${trip.fines.result}`)}</Badge></Row></ul>
				{/if}
				<p class="text-xs text-muted-foreground">{t('trip.fines.note')}</p>
			</CaseCard>
			<CaseCard icon={Plane} title={t('trip.travel')} description={t('trip.travel.help')}>
				<dl class="grid grid-cols-2 gap-3 @lg:grid-cols-3">
					<Field label={t('trip.by')}>{t(`case.trips.mode.${trip.mode}`)}</Field>
					<Field label={t('trip.carrier')}><bdi>{trip.carrier ?? '-'}</bdi></Field>
					<Field label={t('trip.service')}><bdi dir="ltr">{trip.serviceNumber ?? '-'}</bdi></Field>
					<Field label={t('trip.departs')}>{trip.departureAt ? f.dateTime(trip.departureAt) : '-'}</Field>
					<Field label={t('trip.arrives')}>{f.date(trip.arrivalDate)}</Field>
					<Field label={t('trip.leaves')}>{trip.stayDays ? f.date(new Date(Date.parse(trip.arrivalDate) + trip.stayDays * 86_400_000).toISOString().slice(0, 10)) : '-'}</Field>
				</dl>
			</CaseCard>
			<CaseCard icon={TicketsPlane} title={t('trip.airline')} description={t('trip.airline.help')}>
				{#if airline.length}
					<ul>{#each airline as r (r.kind + r.at)}{@const same = compare(r)}<Row title={[t(`case.travel.${r.kind}`), r.reference].filter(Boolean).join(' ')} note={[r.flight, r.kind === 'booked' ? f.date(r.day) : f.dateTime(r.at)].filter(Boolean).join(', ')}><Badge variant={same === null || same === false ? 'destructive' : 'success'}>{same === null ? status(r.kind === 'noShow' ? 'NoShow' : 'Cancelled') : t(same ? 'trip.matches' : 'trip.differs')}</Badge></Row>{/each}</ul>
				{:else}<p class="text-sm text-muted-foreground">{t('trip.airline.none')}</p>{/if}
			</CaseCard>
		</div>

		<div class="grid min-w-0 gap-4 @4xl:col-span-2 @4xl:grid-cols-2 @7xl:col-span-1 @7xl:grid-cols-1">
			<CaseCard icon={ShieldCheck} title={t('trip.checks')} description={t('trip.checks.help')}>
				<ul>{#each record as r (r.name)}<Row title={t(`trip.check.${r.name}` as never)} note={r.note}><Badge variant={r.ok ? 'success' : 'destructive'}>{status(r.ok ? 'Passed' : 'Failed')}</Badge></Row>{/each}</ul>
				{#if p.approval}<div class="grid gap-2 border-t pt-3"><div class="flex flex-wrap items-center gap-2 text-sm"><BadgeCheck class="size-4 text-muted-foreground" aria-hidden="true" /><bdi dir="ltr" class="font-mono">{p.approval.number}</bdi><Badge variant={statusVariant(p.approval.status) as never}>{status(p.approval.status)}</Badge></div><ApprovalActions approval={{ id: p.approval.id, number: p.approval.number, status: p.approval.status, suspendedUntil: p.approval.suspendedUntil, reasonCode: p.approval.statusReasonCode }} may={p.approvalActions} reasons={data.reasons} /></div>{/if}
			</CaseCard>
			<CaseCard icon={GitCompare} title={t('trip.changed')} description={p.approval ? t('trip.changed.help', { date: f.date(p.approval.issuedAt) }) : undefined}>
				<ul>
					{#each p.checks as c (c.checkKind)}
						<Row title={checkName(c.checkKind)} note={[f.dateTime(c.completedAt), c.before ? t('trip.changed.before', { result: status(c.before) }) : t('trip.changed.first')].join(', ')}><Badge variant={!c.completed || !c.result ? 'warning' : (statusVariant(c.result) as never)}>{!c.completed || !c.result ? t('case.rerun.notCompleted') : status(c.result)}</Badge></Row>
					{:else}<li class="text-sm text-muted-foreground">{t('trip.changed.none')}</li>{/each}
				</ul>
			</CaseCard>
			{#if p.entryRights.length}
				<CaseCard icon={ReceiptText} title={t('trip.entryRight')} description={t('trip.entryRight.help')}>
					<ul>{#each p.entryRights as r, i (i)}<Row title={r.typeCode} note={[r.entriesAllowed === null ? '' : t('case.travel.entriesOf', { used: r.entriesUsed, max: r.entriesAllowed }), r.validUntil ? t('trip.until', { date: f.date(r.validUntil) }) : '', r.evisaReference].filter(Boolean).join(', ')}><Badge variant={statusVariant(r.status) as never}>{status(r.status)}</Badge></Row>{/each}</ul>
				</CaseCard>
			{/if}
		</div>
	</div>

	{#if p.earlier.length}
		<CaseCard icon={History} title={t('trip.earlier')} description={t('trip.earlier.help')}>
			<ul>
				{#each p.earlier as e, i (e.checkId ?? i)}
					<Row title={[f.date(e.arrivalDate), e.carrier, e.serviceNumber].filter(Boolean).join(', ')} note={[...e.travel.filter((r) => r.kind === 'entered' || r.kind === 'left').map(move), e.state === 'Clear' ? (e.decidedBy ? t('case.trips.decidedBy', { name: e.decidedBy.name }) : t('case.travel.automatic')) : e.decidedBy ? t('case.trips.decidedBy', { name: e.decidedBy.name }) : '', e.decisionNote ?? ''].filter(Boolean).join('. ')}>
						{#if e.state}<Badge variant={tripVariant(e.state) as never}>{t(`trips.status.${e.state}` as never)}</Badge>{:else}<Badge variant="secondary">{t('case.travel.undeclared')}</Badge>{/if}
						{#if e.checkId}<a class="text-xs font-medium text-primary hover:underline" href={`/trips/${e.checkId}`}>{t('trip.open')}</a>{/if}
					</Row>
				{/each}
			</ul>
		</CaseCard>
	{/if}

	<div class="sticky bottom-3 z-10 flex flex-wrap items-center gap-x-6 gap-y-2 rounded-xl border bg-card/95 px-4 py-3 shadow-md backdrop-blur print:hidden">
		{#if untilArrival > 0}<div class="flex items-center gap-2"><Clock class="size-4 text-primary" aria-hidden="true" /><div><div class="text-xs text-muted-foreground">{t(trip.departureAt ? 'trip.departsIn' : 'trip.arrivesIn')}</div><div class="text-sm font-semibold">{duration(untilArrival, page.data.locale)}</div></div></div>{/if}
		<div class="hidden min-w-0 flex-wrap items-center gap-2 text-sm md:flex"><strong><bdi>{who?.fullName ?? ''}</bdi></strong><span class="font-mono text-muted-foreground">{p.applicationNumber}</span>{#if mine}<Badge variant="success">{t('case.claimedByYou')}</Badge>{/if}{#if findings.length}<Badge variant="warning">{list(findings)}</Badge>{/if}</div>
		<div role="toolbar" aria-label={t('case.actionBar')} class="ms-auto flex flex-wrap items-center justify-end gap-2">
			<a class={buttonClass('outline')} href={`/applications/${p.applicationId}`}><FolderOpen class="size-4" />{t('trip.fullCase')}</a>
			{#if waiting && p.claim.state === 'free' && data.supervisor}<form method="POST" action="?/claim"><input type="hidden" name="applicationId" value={p.applicationId} /><Button type="submit" variant="outline"><Hand />{t('case.claim')}</Button></form>{/if}
			{#if waiting && mine}
				<Button variant="outline" onclick={() => (deciding = 'action')}>{t('trips.status.ActionNeeded')}</Button>
				<Button onclick={() => (deciding = 'clear')}><Check />{t('case.trips.clear')}</Button>
			{/if}
		</div>
	</div>
</div>

<FormDialog bind:open={() => deciding !== null, (v) => !v && (deciding = null)} title={t(deciding === 'clear' ? 'case.trips.clear' : 'trips.status.ActionNeeded')} description={who?.fullName} action="?/decide" hidden={{ applicationId: p.applicationId, clear: String(deciding === 'clear') }} submitLabel={t(deciding === 'clear' ? 'case.trips.clear' : 'trip.action.send')} cancelLabel={t('ui.cancel')}>
	{#if deciding === 'clear' && findings.length}<Alert>{t('trip.clear.despite', { reasons: list(findings) })}</Alert>{/if}
	{#if deciding === 'action'}<p class="text-sm text-muted-foreground">{t('trip.action.help')}</p>{/if}
	<Label>{t(deciding === 'clear' ? 'trip.note.optional' : 'trip.note')}<Textarea name="note" rows={3} maxlength={1000} required={deciding === 'action'} /><span class="text-xs font-normal text-muted-foreground">{t('trip.note.help')}</span></Label>
</FormDialog>
