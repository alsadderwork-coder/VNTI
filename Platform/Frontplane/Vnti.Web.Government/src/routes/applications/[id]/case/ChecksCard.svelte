<!--
	ADR-097: every check once, in one list by subject: its result, what this country's rule makes of it, what was found, and
	how it was done behind a click. Result and rule stay apart (a check may pass and still need a look), and nothing is added
	up. On a phone each check is a small block.
-->
<script lang="ts">
	import { ChevronDown, ClipboardCheck } from '@lucide/svelte';
	import { SvelteSet } from 'svelte/reactivity';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail, ScreeningHit } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import { checkGroups, latestFindings, needsReview, twoLetter, type CheckGroupName, type CheckRow } from './logic.js';

	let { d, ruleName, checkName, mine, nm, onresolve }: { d: CaseDetail; ruleName: (f: CaseDetail['findings'][number]) => string; checkName: (kind: string) => string; mine: boolean; nm: (id: string | null) => string; onresolve: (hit: ScreeningHit) => void } = $props();
	const { t, f: fmt, status, country } = $derived(i18n(page.data.locale));
	const groups = $derived(checkGroups(d));
	const round = $derived(latestFindings(d).round);
	const applicant = $derived(d.package?.applicant);
	const doc = $derived(d.package?.document);
	const hits = $derived([...d.screeningHits].sort((a, b) => Number(b.status === 'Unresolved') - Number(a.status === 'Unresolved')));
	const matched = (name: string) => (name === 'passport' ? t('case.hit.passportName') : `${t(`case.hit.purpose.${name.split(':')[0]}` as never)} (${name.split(':')[1] ?? ''})`);
	const open = new SvelteSet<string>();
	const toggle = (id: string) => (open.has(id) ? open.delete(id) : open.add(id));

	/** A text of this page, when it has one. */
	const known = (key: string, values?: Record<string, string>) => {
		const text = t(key as never, values as never);
		return text === key ? null : text;
	};
	const outcomeVariant: Record<string, string> = { Passed: 'success', Satisfied: 'success', Verified: 'success', Failed: 'destructive', NotSatisfied: 'destructive', ReviewRequired: 'warning', Inconclusive: 'warning', Unverifiable: 'warning' };
	const name = (r: CheckRow) => (r.chip ? t('case.checks.chip') : r.evidence ? (known(`case.checks.name.${r.evidence.kind}`) ?? status(r.evidence.kind)) : r.check ? checkName(r.check.checkKind) : ruleName(r.findings[0]));

	function result(r: CheckRow): { text: string; variant: string } | null {
		const unresolved = r.id === 'check-screening' ? hits.filter((h) => h.status === 'Unresolved' || h.status === 'Confirmed').length : 0;
		if (unresolved) return { text: t(unresolved === 1 ? 'case.checks.match' : 'case.checks.matches', { count: unresolved }), variant: 'destructive' };
		if (r.chip) return { text: status(r.chip), variant: outcomeVariant[r.chip] ?? 'secondary' };
		if (r.evidence) return { text: `${status(r.evidence.outcome)}${r.evidence.confidence !== null ? ` ${r.evidence.confidence.toFixed(2)}` : ''}`, variant: outcomeVariant[r.evidence.outcome] ?? 'secondary' };
		if (r.check) return r.check.status === 'Unavailable' ? { text: status('Unavailable'), variant: 'warning' } : { text: status(r.check.resultCode), variant: statusVariant(r.check.resultCode) };
		return null;
	}

	// ADR-079, ADR-083: the home country's officer checked a passport without a chip, or whose chip could not be read. The
	// texts are SvcDocumentReview.OfficerMethod and UnreadChipMethod.
	const officer = (method: string | null | undefined) => (method?.startsWith('no chip: an officer') ? t('case.chip.officerChecked') : method?.startsWith('chip not read: an officer') ? t('case.chip.officerCheckedUnread') : null);
	const upper = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);

	/** In plain words; the rule's own explanation joins when the result alone does not say why it needs a look. */
	function found(r: CheckRow): string[] {
		const why = r.findings.filter((x) => needsReview(x.outcome)).map((x) => upper(x.explanation));
		if (r.chip) return [t(`case.chip.help.${r.chip}` as never)];
		if (r.evidence) {
			const e = r.evidence;
			const printed = e.method?.startsWith('printed MRZ');
			const base =
				e.kind === 'DocumentDataMatch' && (e.outcome === 'Passed' || e.outcome === 'Failed')
					? t(printed ? (e.outcome === 'Passed' ? 'case.chip.printedMatch' : 'case.chip.printedMismatch') : e.outcome === 'Passed' ? 'case.chip.dataMatch' : 'case.chip.dataMismatch')
					: e.kind === 'ChipAuthenticity'
						? known(`case.chip.authenticity.${e.outcome}`)
						: ((e.kind === 'DocumentAuthenticity' ? officer(e.method) : null) ?? known(`case.checks.found.${e.outcome}`, { when: fmt.dateTime(e.observedAt) }));
			return e.outcome === 'Passed' && why.length ? why : [base ?? fmt.dateTime(e.observedAt)];
		}
		if (r.check) {
			const c = r.check;
			if (c.status === 'Unavailable') return [t('case.checks.unavailable', { when: fmt.dateTime(c.completedAt) })];
			return [`${c.resultCode === 'clear' ? t('case.checks.noMatch') : (c.detail ?? status(c.resultCode))}, ${fmt.dateTime(c.completedAt)}`];
		}
		return r.findings.map((x) => upper(x.explanation));
	}

	/** How it was done, for who wants to know. */
	function details(r: CheckRow): string[] {
		const e = r.evidence;
		const c = r.check;
		return [
			...(e
				? [
						[status(e.kind), e.provider, fmt.dateTime(e.observedAt)].filter(Boolean).join(', '),
						[e.method, e.modality, e.confidence !== null ? t('case.confidence', { value: e.confidence.toFixed(2) }) : '', e.quality != null ? t('case.identity.quality', { value: e.quality }) : '', e.assuranceLevel != null ? t('case.identity.assurance', { value: e.assuranceLevel }) : '', e.processingLocation ? t('case.identity.where', { place: e.processingLocation }) : ''].filter(Boolean).join(', ') || t('case.identity.noDetail')
					]
				: []),
			...(c ? [[c.checkKind, c.provider, c.reference, fmt.dateTime(c.completedAt)].filter(Boolean).join(', '), c.detail ?? ''] : []),
			...r.findings.map((x) => t('case.checks.rule', { rule: ruleName(x), code: x.ruleId, explanation: x.explanation }))
		].filter(Boolean);
	}

	const note = (g: CheckGroupName) =>
		g === 'passport' && doc ? `${doc.number}, ${country(twoLetter(doc.issuingCountry))}`
		: g === 'person' && d.photos?.some((p) => p.kind !== 'trip') ? t('case.checks.photos')
		: g === 'security' && applicant ? `${t('case.screening.names')} ${[`${applicant.givenNames} ${applicant.surname}`, ...(applicant.names ?? []).map((n) => `${n.givenNames} ${n.surname}`)].join(t('common.listSeparator'))}`
		: '';
	const columns = 'grid grid-cols-[minmax(0,1fr)_auto] gap-x-3 gap-y-1.5 @2xl:grid-cols-[11rem_7.5rem_9rem_minmax(0,1fr)_2rem] @2xl:items-center';
</script>

{#snippet hit(h: ScreeningHit)}
	<div class={['grid gap-2 rounded-lg border bg-card p-3 text-sm', h.status === 'Unresolved' && 'border-destructive/40']}>
		<div class="flex flex-wrap items-center justify-between gap-2">
			<span class="font-semibold">{h.source} <span class="text-xs font-normal text-muted-foreground">({h.sourceKind}, {t('case.hits.list', { version: h.listVersion })})</span></span>
			<Badge variant={h.status === 'Unresolved' || h.status === 'Confirmed' ? 'destructive' : 'outline'}>{status(h.status)}</Badge>
		</div>
		<div class="text-xs">{t('case.hits.match', { type: status(h.matchType), confidence: h.confidence.toFixed(2), when: fmt.dateTime(h.observedAt) })}</div>
		<dl class="grid grid-cols-2 gap-3 text-xs">
			<div><dt class="text-muted-foreground">{t('case.screening.traveller')}</dt><dd class="font-medium break-words"><bdi>{applicant ? `${applicant.givenNames} ${applicant.surname}` : d.summary.applicantName}</bdi>{#if applicant}<br />{fmt.date(applicant.dateOfBirth)}, {applicant.nationality}{/if}</dd></div>
			<div><dt class="text-muted-foreground">{t('case.screening.list')}</dt><dd class="font-mono break-words"><bdi dir="ltr">{h.matchAttributes}</bdi></dd></div>
		</dl>
		{#if h.matchedName}<div class="text-xs text-muted-foreground">{t('case.hit.matchedName', { name: matched(h.matchedName) })}</div>{/if}
		{#if h.status === 'Unresolved' && mine}
			<!-- OP item 15: only the person holding the case resolves a hit (ADR-085). -->
			<div><Button size="sm" onclick={() => onresolve(h)}>{t('case.hits.resolve')}</Button></div>
		{:else if h.status !== 'Unresolved'}
			<div class="text-xs text-muted-foreground">{t('case.hits.resolvedBy', { name: nm(h.resolvedBy), resolution: h.resolution ?? '' })}</div>
		{/if}
	</div>
{/snippet}

<CaseCard id="checks" icon={ClipboardCheck} title={t('case.checks.title')} description={`${t('case.checks.help')}${round > 1 ? ` ${t('case.checks.round', { round })}` : ''}`}>
	<div class="@container">
		<div role="table" aria-label={t('case.checks.title')} class="grid gap-1 text-sm">
			<div role="row" class={[columns, 'hidden px-2 text-xs text-muted-foreground @2xl:grid']}>
				<span role="columnheader">{t('case.checks.check')}</span><span role="columnheader">{t('case.checks.result')}</span><span role="columnheader">{t('case.checks.own')}</span><span role="columnheader">{t('case.checks.found')}</span><span role="columnheader" class="sr-only">{t('case.checks.details')}</span>
			</div>
			{#each groups as g (g.name)}
				<div role="rowgroup" class="grid gap-1">
					<div role="row" class="flex flex-wrap items-baseline gap-x-2 rounded-lg bg-muted px-2 py-1.5">
						<h3 role="cell" class="text-sm font-semibold">{t(`case.checks.group.${g.name}`)}</h3>
						{#if note(g.name)}<span class="min-w-0 text-xs break-words text-muted-foreground"><bdi>{note(g.name)}</bdi></span>{/if}
					</div>
					{#each g.rows as r (r.id)}
						{@const out = result(r)}
						<div role="row" id={r.id} class={['scroll-mt-20 rounded-lg px-2 py-2', columns, r.attention && 'bg-warning-subtle']}>
							<strong role="cell" class="font-semibold break-words">{name(r)}</strong>
							<span role="cell" class="hidden @2xl:block">{#if out}<Badge variant={out.variant as never}>{out.text}</Badge>{/if}</span>
							<span role="cell" class="hidden flex-wrap gap-1 @2xl:flex">{@render rule(r)}</span>
							<span role="cell" class="col-span-2 row-start-3 text-xs break-words text-muted-foreground @2xl:col-span-1 @2xl:row-start-auto">{#each found(r) as line, i (i)}<span class="block" dir="auto">{line}</span>{/each}</span>
							<span role="cell" class="justify-self-end"><button type="button" class="inline-flex size-8 cursor-pointer items-center justify-center rounded-md text-muted-foreground hover:bg-accent hover:text-foreground" aria-expanded={open.has(r.id)} aria-label={t('case.checks.how', { check: name(r) })} onclick={() => toggle(r.id)}><ChevronDown class={['size-4 transition-transform', open.has(r.id) && 'rotate-180']} /></button></span>
							<span role="cell" class="col-span-2 row-start-2 flex flex-wrap items-center gap-1 @2xl:hidden">{#if out}<Badge variant={out.variant as never}>{out.text}</Badge>{/if}{#if r.findings.length}<span class="ms-1 text-xs text-muted-foreground">{t('case.checks.own')}:</span>{/if}{@render rule(r)}</span>
							{#if open.has(r.id)}
								<div role="cell" class="col-span-full grid gap-1 rounded-md border bg-card px-3 py-2 text-xs break-words text-muted-foreground">{#each details(r) as line, i (i)}<div dir="auto">{line}</div>{/each}</div>
							{/if}
							{#if r.id === 'check-screening' && hits.length}
								<div role="cell" class="col-span-full grid gap-2">{#each hits as h (h.id)}{@render hit(h)}{/each}<p class="text-xs text-muted-foreground">{t('case.hits.description')}</p></div>
							{/if}
						</div>
					{/each}
				</div>
			{/each}
		</div>
	</div>
</CaseCard>

{#snippet rule(r: CheckRow)}
	{#each r.findings as x (x.ruleId)}<span title={ruleName(x)}><Badge variant={(outcomeVariant[x.outcome] ?? 'secondary') as never}>{status(x.outcome)}</Badge></span>{:else}<span class="text-xs text-muted-foreground">{t('case.checks.noRule')}</span>{/each}
{/snippet}
