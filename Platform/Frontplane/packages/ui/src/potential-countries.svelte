<script lang="ts" module>
	export type { PotentialCountries } from './potential-countries/types.js';
</script>

<script lang="ts">
	import { ChevronDown, ExternalLink, Info } from '@lucide/svelte';
	import { translator, type Locale } from './i18n.js';
	import { ar, en } from './potential-countries/messages.js';
	import { notResearched, perYearUsd, segments, type Country, type PotentialCountries, type Source } from './potential-countries/types.js';

	/**
	 * "Potential member countries" (management research page, public). Everything shown comes from the
	 * research data file: groups, countries, agreements, programmes and features are never hard-coded,
	 * so a new version of the file needs no code change. Country scores are market scores; the page
	 * never shows a score for a traveller.
	 */
	let { data, locale = 'en' }: { data: PotentialCountries; locale?: Locale } = $props();
	const t = $derived(translator({ en, ar }, locale));

	// Categorical slots in fixed order (validated default palette); a group keeps its colour across filters.
	const slots = ['#257de0', '#f47230', '#00b894', '#f2a600', '#ee7fac', '#008a17', '#7a5af5', '#8c8c8c'];
	const groups = $derived(data.meta.researchGroups);
	const colourOf = (group: string) => slots[Math.min(Math.max(groups.indexOf(group), 0), slots.length - 1)];

	const max = $derived(data.scoringDimensions.length * 5);
	const ranked = $derived([...data.countries].sort((a, b) => b.score.total - a.score.total || a.name.localeCompare(b.name)));
	const tier1 = $derived(Object.keys(data.meta.tiers)[0]);
	const programmeCount = $derived(data.benchmark.programmes.filter((p) => p.id !== 'vnti').length);
	const tiers = $derived(Object.keys(data.meta.tiers).filter((tier) => data.countries.some((c) => c.tier === tier)));
	const propositions = $derived([...new Set(data.countries.map((c) => c.score.propositionType))]);
	// Every profile field any country has, in first-seen order; a field a country lacks shows as not researched.
	const fieldOrder = $derived([...new Set(data.countries.flatMap((c) => Object.keys(c.profile)))]);
	const categories = $derived([...new Set(data.agreements.map((a) => a.category))]);
	const asOf = $derived(new Intl.DateTimeFormat(locale === 'ar' ? 'ar-u-nu-latn' : 'en-GB', { dateStyle: 'long' }).format(new Date(data.meta.asOf)));

	// Benchmark fees that can be compared per year (stated USD amount or free), largest first.
	const feeBars = $derived(
		(data.pricing?.benchmarkFees ?? [])
			.map((row) => ({ programme: row.programme, value: perYearUsd(row.perYear) }))
			.filter((row): row is { programme: string; value: number } => row.value !== null)
			.sort((a, b) => b.value - a.value)
	);
	const feeMax = $derived(Math.max(1, ...feeBars.map((row) => row.value)));

	let group = $state('');
	let tier = $state('');
	let proposition = $state('');
	let open = $state<Record<string, boolean>>({});

	const shown = $derived(
		ranked.filter((c) => (!group || c.researchGroup === group) && (!tier || c.tier === tier) && (!proposition || c.score.propositionType === proposition))
	);

	const regionCards = $derived(
		groups.map((name) => {
			const members = ranked.filter((c) => c.researchGroup === name);
			return { name, count: members.length, top: members[0], tier1: members.filter((c) => c.tier === tier1).map((c) => c.name) };
		})
	);

	const fieldLabel = (key: string) => {
		const text = t(`pc.field.${key}`);
		return text === `pc.field.${key}` ? key.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/^./, (s) => s.toUpperCase()) : text;
	};

	const tierClass = (value: string) =>
		value === tier1
			? 'bg-primary text-primary-foreground'
			: value === Object.keys(data.meta.tiers)[1]
				? 'bg-info-subtle text-info'
				: Object.keys(data.meta.tiers).indexOf(value) === Object.keys(data.meta.tiers).length - 1
					? 'bg-muted text-muted-foreground line-through decoration-muted-foreground/50'
					: 'bg-secondary text-secondary-foreground';

	const relevanceClass: Record<string, string> = {
		Direct: 'bg-primary text-primary-foreground',
		Partner: 'bg-info-subtle text-info',
		Precedent: 'bg-success-subtle text-success',
		Indirect: 'bg-secondary text-secondary-foreground',
		Constraint: 'bg-warning-subtle text-foreground',
		Context: 'bg-muted text-foreground',
		'Not in force': 'bg-muted text-muted-foreground'
	};

	const chip = (active: boolean) =>
		`rounded-full border px-3 py-1 text-xs font-medium transition-colors ${active ? 'border-primary bg-primary text-primary-foreground' : 'bg-white/70 hover:bg-muted'}`;

	const nav = $derived([
		{ id: 'overview', label: t('pc.nav.overview') },
		{ id: 'countries', label: t('pc.nav.countries') },
		{ id: 'agreements', label: t('pc.nav.agreements') },
		{ id: 'benchmark', label: t('pc.nav.benchmark') },
		...(data.pricing ? [{ id: 'pricing', label: t('pc.nav.pricing') }] : [])
	]);

	const programmeFields = ['operator', 'model', 'countries', 'eligibility', 'scale', 'fee', 'validity', 'benefit', 'visaEffect', 'decisions', 'dataModel', 'credential'] as const;

	function toggle(country: Country) {
		open[country.iso2] = !open[country.iso2];
	}
</script>

{#snippet rich(text: string | null | undefined)}{#each segments(text) as part, i (i)}{#if part.href}<a
				class="text-primary underline-offset-2 hover:underline"
				href={part.href}
				target="_blank"
				rel="noopener noreferrer">{part.text}</a
			>{:else}{part.text}{/if}{/each}{/snippet}

{#snippet sources(list: Source[])}
	{#if list.length}
		<ul class="mt-1 flex flex-wrap gap-x-3 gap-y-1 text-xs">
			{#each list as source, i (i)}
				<li>
					<a class="inline-flex items-center gap-1 text-primary hover:underline" href={source.url} target="_blank" rel="noopener noreferrer" lang="en"
						>{source.title}<ExternalLink class="size-3" aria-hidden="true" /></a>
				</li>
			{/each}
		</ul>
	{/if}
{/snippet}

{#snippet letters(values: string[], legend: Record<string, string>)}
	{#each values as value, i (i)}
		<abbr title={legend[value] ?? value} class="rounded bg-muted px-1.5 py-0.5 font-mono text-[11px] no-underline">{value}</abbr>
	{/each}
{/snippet}

<div class="grid gap-10">
	<header class="grid gap-4">
		<div>
			<h1 class="text-3xl font-semibold tracking-tight text-brand-navy">{t('pc.title')}</h1>
			<p class="mt-2 max-w-3xl text-sm text-muted-foreground">{t('pc.subtitle', { date: asOf })}</p>
			<p class="mt-1 text-xs text-muted-foreground">{t('pc.version', { version: data.meta.version })}{locale !== 'en' ? ` · ${t('pc.contentLanguage')}` : ''}</p>
		</div>
		<div role="note" class="flex items-start gap-3 rounded-2xl border border-warning/40 bg-warning-subtle px-4 py-3 text-sm">
			<Info class="mt-0.5 size-4 shrink-0" aria-hidden="true" />
			<p><strong lang="en">{data.meta.status}</strong> {t('pc.banner')}</p>
		</div>
		<nav aria-label={t('pc.title')} class="sticky top-0 z-20 -mx-1 flex flex-wrap gap-1 rounded-xl bg-white/80 p-1 backdrop-blur print:hidden">
			{#each nav as item (item.id)}
				<a class="rounded-lg px-3 py-1.5 text-sm font-medium hover:bg-muted" href={`#${item.id}`}>{item.label}</a>
			{/each}
		</nav>
	</header>

	<!-- 1. Overview -->
	<section id="overview" aria-labelledby="pc-overview" class="grid scroll-mt-16 gap-6">
		<h2 id="pc-overview" class="text-xl font-semibold">{t('pc.nav.overview')}</h2>
		<div class="grid grid-cols-2 gap-3 lg:grid-cols-4">
			{#each [{ label: t('pc.kpi.countries'), value: data.countries.length }, { label: t('pc.kpi.tier1'), value: data.countries.filter((c) => c.tier === tier1).length }, { label: t('pc.kpi.agreements'), value: data.agreements.length }, { label: t('pc.kpi.programmes'), value: programmeCount }] as kpi (kpi.label)}
				<div class="rounded-2xl border bg-card p-4 shadow-sm">
					<p class="text-xs font-medium text-muted-foreground">{kpi.label}</p>
					<p class="mt-1 text-3xl font-semibold tabular-nums text-brand-navy">{kpi.value}</p>
				</div>
			{/each}
		</div>

		<div class="rounded-2xl border bg-card p-5 shadow-sm">
			<div class="flex flex-wrap items-end justify-between gap-3">
				<div>
					<h3 class="font-semibold">{t('pc.chart.title')}</h3>
					<p class="text-xs text-muted-foreground">{t('pc.chart.lead')}</p>
				</div>
				<ul class="flex flex-wrap gap-3 text-xs" aria-label={t('pc.chart.legend')}>
					{#each groups as name (name)}
						<li class="flex items-center gap-1.5" lang="en"><span class="size-2.5 rounded-sm" style:background-color={colourOf(name)}></span>{name}</li>
					{/each}
				</ul>
			</div>
			<ol class="mt-4 grid gap-1">
				{#each ranked as country (country.iso2)}
					<li class="group grid grid-cols-[minmax(7rem,11rem)_1fr_auto] items-center gap-3 rounded-md px-1 py-0.5 hover:bg-muted/60">
						<span class="truncate text-sm" lang="en" title={country.name}>{country.name}</span>
						<span class="relative h-4 rounded bg-muted/70" title={`${country.name}: ${country.score.total}/${max} · ${country.researchGroup} · ${country.tier}`}>
							<span
								class="absolute inset-y-0 start-0 rounded-e"
								style:width={`${(country.score.total / max) * 100}%`}
								style:background-color={colourOf(country.researchGroup)}></span>
						</span>
						<span class="flex items-center gap-2 text-sm tabular-nums">
							<span class="w-6 text-end font-medium">{country.score.total}</span>
							{#if country.researchDepth === 'screening'}
								<span class="rounded-full border border-dashed px-2 py-0.5 text-[10px] font-medium text-muted-foreground" title={data.meta.researchDepth.screening}>{t('pc.screening')}</span>
							{:else}
								<span class="invisible px-2 text-[10px]" aria-hidden="true">{t('pc.screening')}</span>
							{/if}
						</span>
					</li>
				{/each}
			</ol>
		</div>

		<div>
			<h3 class="mb-3 font-semibold">{t('pc.regions')}</h3>
			<div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
				{#each regionCards as region (region.name)}
					<div class="rounded-2xl border bg-card p-4 shadow-sm" style:border-top-color={colourOf(region.name)} style:border-top-width="4px">
						<p class="font-semibold" lang="en">{region.name}</p>
						<p class="text-xs text-muted-foreground">{t('pc.region.count', { count: region.count })}</p>
						<dl class="mt-3 grid gap-2 text-sm">
							<div>
								<dt class="text-xs text-muted-foreground">{t('pc.region.top')}</dt>
								<dd lang="en">{region.top ? `${region.top.name} ${region.top.score.total}/${max}` : t('pc.region.none')}</dd>
							</div>
							<div>
								<dt class="text-xs text-muted-foreground">{t('pc.region.tier1')}</dt>
								<dd lang="en">{region.tier1.length ? region.tier1.join(', ') : t('pc.region.none')}</dd>
							</div>
						</dl>
					</div>
				{/each}
			</div>
		</div>

		<div class="rounded-2xl border bg-card p-5 shadow-sm">
			<h3 class="font-semibold">{t('pc.findings')}</h3>
			<ul class="mt-3 grid list-disc gap-2 ps-5 text-sm" lang="en" dir="auto">
				{#each data.keyFindings as finding, i (i)}<li>{@render rich(finding)}</li>{/each}
			</ul>
		</div>
	</section>

	<!-- 2. Countries -->
	<section id="countries" aria-labelledby="pc-countries" class="grid scroll-mt-16 gap-4">
		<h2 id="pc-countries" class="text-xl font-semibold">{t('pc.nav.countries')}</h2>
		<div class="grid gap-2">
			{#each [{ label: t('pc.filter.group'), values: groups, get: () => group, set: (v: string) => (group = v) }, { label: t('pc.filter.tier'), values: tiers, get: () => tier, set: (v: string) => (tier = v) }, { label: t('pc.filter.proposition'), values: propositions, get: () => proposition, set: (v: string) => (proposition = v) }] as filter (filter.label)}
				<div class="flex flex-wrap items-center gap-1.5" role="group" aria-label={filter.label}>
					<span class="w-24 text-xs font-medium text-muted-foreground">{filter.label}</span>
					<button type="button" class={chip(filter.get() === '')} aria-pressed={filter.get() === ''} onclick={() => filter.set('')}>{t('pc.filter.all')}</button>
					{#each filter.values as value (value)}
						<button type="button" class={chip(filter.get() === value)} aria-pressed={filter.get() === value} onclick={() => filter.set(value)} lang="en">{value}</button>
					{/each}
				</div>
			{/each}
			<p class="text-xs text-muted-foreground" aria-live="polite">{t('pc.filter.shown', { count: shown.length, total: data.countries.length })}</p>
		</div>

		<div class="overflow-x-auto rounded-2xl border bg-card shadow-sm">
			<table class="w-full min-w-[56rem] text-sm">
				<thead class="bg-muted/60 text-xs text-muted-foreground">
					<tr>
						<th class="px-3 py-2 text-start font-medium">{t('pc.col.country')}</th>
						<th class="px-3 py-2 text-start font-medium">{t('pc.col.subRegion')}</th>
						<th class="px-3 py-2 text-start font-medium">{t('pc.col.blocs')}</th>
						<th class="px-3 py-2 text-end font-medium">{t('pc.col.score')}</th>
						<th class="px-3 py-2 text-end font-medium">{t('pc.col.withoutD2')}</th>
						<th class="px-3 py-2 text-start font-medium">{t('pc.col.proposition')}</th>
						<th class="px-3 py-2 text-start font-medium">{t('pc.col.tier')}</th>
						<th class="px-3 py-2 text-start font-medium">{t('pc.col.depth')}</th>
					</tr>
				</thead>
				<tbody lang="en">
					{#each shown as country (country.iso2)}
						<tr class="border-t align-top hover:bg-muted/40">
							<td class="px-3 py-2">
								<button
									type="button"
									class="flex items-center gap-2 text-start font-medium"
									aria-expanded={!!open[country.iso2]}
									aria-controls={`pc-detail-${country.iso2}`}
									aria-label={t('pc.details.show', { name: country.name })}
									onclick={() => toggle(country)}>
									<ChevronDown class={`size-4 shrink-0 transition-transform ${open[country.iso2] ? 'rotate-180' : ''}`} aria-hidden="true" />
									<span class="size-2.5 shrink-0 rounded-sm" style:background-color={colourOf(country.researchGroup)} aria-hidden="true"></span>
									{country.name}
								</button>
							</td>
							<td class="px-3 py-2">{country.subRegion}</td>
							<td class="px-3 py-2 text-xs">{country.blocs.join(', ')}</td>
							<td class="px-3 py-2 text-end font-semibold tabular-nums">{country.score.total}</td>
							<td class="px-3 py-2 text-end tabular-nums">{country.score.totalWithoutD2}</td>
							<td class="px-3 py-2"><abbr class="no-underline" title={data.meta.propositionTypes[country.score.propositionType] ?? ''}>{country.score.propositionType}</abbr></td>
							<td class="px-3 py-2"><span class={`rounded-full px-2 py-0.5 text-xs font-medium whitespace-nowrap ${tierClass(country.tier)}`}>{country.tier}</span></td>
							<td class="px-3 py-2 text-xs"><span lang={locale}>{country.researchDepth === 'screening' ? t('pc.screening') : country.researchDepth === 'full' ? t('pc.full') : country.researchDepth}</span></td>
						</tr>
						{#if open[country.iso2]}
							<tr id={`pc-detail-${country.iso2}`} class="border-t bg-muted/20">
								<td colspan="8" class="px-4 py-4">
									<div class="grid gap-6 lg:grid-cols-[22rem_1fr]">
										<div>
											<h4 class="mb-2 text-sm font-semibold">{t('pc.details.scores')}</h4>
											<ul class="grid gap-2">
												{#each data.scoringDimensions as dim (dim.code)}
													{@const d = country.score.dimensions[dim.code]}
													{#if d}
														<li class="rounded-lg border bg-card p-2.5">
															<div class="flex items-center justify-between gap-2 text-xs">
																<span class="font-medium">{dim.code} {dim.name}{d.lowConfidence ? ' *' : ''}</span>
																<span class="font-semibold tabular-nums" title={dim.levels[String(d.score)] ?? ''}>{d.score}/5</span>
															</div>
															<div class="mt-1.5 flex gap-0.5" aria-hidden="true">
																{#each [1, 2, 3, 4, 5] as step (step)}
																	<span class={`h-1.5 flex-1 rounded-full ${step <= d.score ? '' : 'bg-muted'}`} style:background-color={step <= d.score ? colourOf(country.researchGroup) : undefined}></span>
																{/each}
															</div>
															<p class="mt-1.5 text-xs text-muted-foreground">{@render rich(d.justification)}</p>
															{@render sources(d.sources)}
														</li>
													{/if}
												{/each}
											</ul>
											<p class="mt-2 text-xs text-muted-foreground">{t('pc.details.lowConfidence')}</p>
										</div>
										<div class="grid content-start gap-5">
											<div>
												<h4 class="mb-2 text-sm font-semibold">{t('pc.details.conclusions')}</h4>
												{#each country.conclusions as conclusion, i (i)}
													<p class="rounded-lg border-s-4 border-primary bg-card p-3 text-sm">{@render rich(conclusion)}</p>
												{/each}
											</div>
											<div>
												<h4 class="mb-2 text-sm font-semibold">{t('pc.details.profile')}</h4>
												<dl class="grid gap-3 md:grid-cols-2">
													{#each fieldOrder as key (key)}
														{@const field = country.profile[key]}
														{@const muted = notResearched(field)}
														<div class={`rounded-lg border bg-card p-3 ${muted ? 'opacity-60' : ''}`}>
															<dt class="flex flex-wrap items-center gap-1.5 text-xs font-semibold">
																{fieldLabel(key)}
																{#if field}
																	{@render letters(field.labels, data.meta.evidenceLabels)}
																	{@render letters(field.confidence, data.meta.confidence)}
																{/if}
															</dt>
															<dd class="mt-1 text-sm">
																{#if muted || !field}<span class="italic text-muted-foreground">{t('pc.details.notResearched')}</span>{:else}{@render rich(field.finding)}{/if}
																{#if field}{@render sources(field.sources)}{/if}
															</dd>
														</div>
													{/each}
												</dl>
											</div>
										</div>
									</div>
								</td>
							</tr>
						{/if}
					{/each}
				</tbody>
			</table>
		</div>

		<details class="rounded-2xl border bg-card p-4 text-sm shadow-sm">
			<summary class="cursor-pointer font-semibold">{t('pc.legend')}</summary>
			<div class="mt-3 grid gap-4 md:grid-cols-2" lang="en">
				{#each [{ title: t('pc.legend.labels'), entries: data.meta.evidenceLabels }, { title: t('pc.legend.confidence'), entries: data.meta.confidence }, { title: t('pc.legend.propositions'), entries: data.meta.propositionTypes }, { title: t('pc.legend.tiers'), entries: data.meta.tiers }, { title: t('pc.legend.depth'), entries: data.meta.researchDepth }] as block (block.title)}
					<div>
						<h4 class="mb-1 text-xs font-semibold text-muted-foreground">{block.title}</h4>
						<dl class="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
							{#each Object.entries(block.entries) as [code, text] (code)}<dt class="font-mono text-xs">{code}</dt><dd class="text-xs">{text}</dd>{/each}
						</dl>
					</div>
				{/each}
				<div class="md:col-span-2">
					<h4 class="mb-1 text-xs font-semibold text-muted-foreground">{t('pc.legend.dimensions')}</h4>
					<dl class="grid gap-2">
						{#each data.scoringDimensions as dim (dim.code)}
							<div>
								<dt class="text-xs font-medium">{dim.code} {dim.name}</dt>
								<dd class="text-xs text-muted-foreground">{Object.entries(dim.levels).map(([level, text]) => `${level}: ${text}`).join(' · ')}</dd>
							</div>
						{/each}
					</dl>
				</div>
			</div>
		</details>
	</section>

	<!-- 3. Agreements -->
	<section id="agreements" aria-labelledby="pc-agreements" class="grid scroll-mt-16 gap-4">
		<div>
			<h2 id="pc-agreements" class="text-xl font-semibold">{t('pc.nav.agreements')}</h2>
			<p class="text-sm text-muted-foreground">{t('pc.agreements.lead')}</p>
		</div>
		{#each categories as category (category)}
			<div class="grid gap-2">
				<h3 class="font-semibold" lang="en">{category}</h3>
				<div class="overflow-x-auto rounded-2xl border bg-card shadow-sm">
					<table class="w-full min-w-[64rem] text-sm" lang="en">
						<thead class="bg-muted/60 text-xs text-muted-foreground">
							<tr>
								<th class="min-w-[14rem] px-3 py-2 text-start font-medium">{t('pc.ag.name')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.ag.region')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.ag.participants')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.ag.status')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.ag.relevance')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.ag.how')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.ag.confidence')}</th>
							</tr>
						</thead>
						<tbody>
							{#each data.agreements.filter((a) => a.category === category) as agreement, i (i)}
								<tr class="border-t align-top">
									<td class="px-3 py-2">
										<p class="font-medium">{agreement.name}</p>
										<details class="mt-1 text-xs">
											<summary class="cursor-pointer text-muted-foreground">{t('pc.ag.more')}</summary>
											<dl class="mt-1 grid gap-1">
												<dt class="font-medium">{t('pc.ag.institution')}</dt><dd>{@render rich(agreement.institution)}</dd>
												<dt class="font-medium">{t('pc.ag.information')}</dt><dd>{@render rich(agreement.informationExchanged)}</dd>
												<dt class="font-medium">{t('pc.ag.legalBasis')}</dt><dd>{@render rich(agreement.legalBasis)}</dd>
											</dl>
										</details>
										{@render sources(agreement.sources)}
									</td>
									<td class="px-3 py-2 text-xs">{agreement.region}</td>
									<td class="px-3 py-2 text-xs">{@render rich(agreement.participants)}</td>
									<td class="px-3 py-2 text-xs">{@render rich(agreement.status)}</td>
									<td class="px-3 py-2"><span class={`rounded-full px-2 py-0.5 text-xs font-medium whitespace-nowrap ${relevanceClass[agreement.relevanceToVnti] ?? 'bg-muted text-foreground'}`}>{agreement.relevanceToVnti}</span></td>
									<td class="px-3 py-2 text-xs">{@render rich(agreement.howItSupportsVnti)}</td>
									<td class="px-3 py-2 font-mono text-xs">{agreement.confidence}</td>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
			</div>
		{/each}
	</section>

	<!-- 4. Benchmark -->
	<section id="benchmark" aria-labelledby="pc-benchmark" class="grid scroll-mt-16 gap-4">
		<div>
			<h2 id="pc-benchmark" class="text-xl font-semibold">{t('pc.nav.benchmark')}</h2>
			<p class="text-sm text-muted-foreground">{t('pc.benchmark.lead')}</p>
		</div>
		<div class="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
			{#each data.benchmark.programmes as programme (programme.id)}
				{@const ours = programme.id === 'vnti'}
				<article class={`rounded-2xl border bg-card p-4 shadow-sm ${ours ? 'border-2 border-dashed border-primary' : ''}`} lang="en">
					<div class="flex items-start justify-between gap-2">
						<h3 class="font-semibold">{programme.name}</h3>
						{#if ours}<span class="shrink-0 rounded-full bg-primary px-2 py-0.5 text-[11px] font-medium text-primary-foreground" lang={locale}>{t('pc.benchmark.proposed')}</span>{/if}
					</div>
					<dl class="mt-3 grid gap-1.5 text-xs">
						{#each programmeFields as key (key)}
							<div class="grid grid-cols-[6.5rem_1fr] gap-2">
								<dt class="text-muted-foreground" lang={locale}>{t(`pc.pg.${key}`)}</dt>
								<dd>{@render rich(programme[key])}</dd>
							</div>
						{/each}
						<div class="grid grid-cols-[6.5rem_1fr] gap-2">
							<dt class="text-muted-foreground" lang={locale}>{t('pc.pg.confidence')}</dt>
							<dd class="font-mono">{programme.confidence}</dd>
						</div>
					</dl>
					{@render sources(programme.sources)}
				</article>
			{/each}
		</div>

		<div class="grid gap-2">
			<h3 class="font-semibold">{t('pc.matrix')}</h3>
			<div class="overflow-x-auto rounded-2xl border bg-card shadow-sm">
				<table class="w-full min-w-[60rem] text-xs" lang="en">
					<thead class="bg-muted/60 text-muted-foreground">
						<tr>
							<th class="sticky start-0 bg-muted px-3 py-2 text-start font-medium" lang={locale}>{t('pc.matrix.feature')}</th>
							{#each data.benchmark.programmes as programme (programme.id)}
								<th class={`px-3 py-2 text-start font-medium ${programme.id === 'vnti' ? 'bg-primary/10 text-primary' : ''}`}>{programme.name}</th>
							{/each}
						</tr>
					</thead>
					<tbody>
						{#each data.benchmark.featureMatrix as row (row.feature)}
							<tr class="border-t align-top">
								<th scope="row" class="sticky start-0 bg-card px-3 py-2 text-start font-medium">{row.feature}</th>
								{#each data.benchmark.programmes as programme (programme.id)}
									<td class={`px-3 py-2 ${programme.id === 'vnti' ? 'bg-primary/5' : ''}`}>{@render rich(row.values[programme.id] ?? '')}</td>
								{/each}
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
		</div>
	</section>

	{#if data.pricing}
		{@const pricing = data.pricing}
		<!-- 5. Pricing -->
		<section id="pricing" aria-labelledby="pc-pricing" class="grid scroll-mt-16 gap-4">
			<div>
				<h2 id="pc-pricing" class="text-xl font-semibold">{t('pc.nav.pricing')}</h2>
				<p class="text-sm text-muted-foreground">{t('pc.pricing.lead')}</p>
			</div>
			<div role="note" class="flex items-start gap-3 rounded-2xl border border-warning/40 bg-warning-subtle px-4 py-3 text-sm" lang="en" dir="auto">
				<Info class="mt-0.5 size-4 shrink-0" aria-hidden="true" />
				<p>{@render rich(pricing.status)}</p>
			</div>

			<div class="grid gap-2">
				<h3 class="font-semibold">{t('pc.pricing.feeModel')}</h3>
				<div class="overflow-x-auto rounded-2xl border bg-card shadow-sm">
					<table class="w-full min-w-[48rem] text-sm">
						<thead class="bg-muted/60 text-xs text-muted-foreground">
							<tr>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pricing.line')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pricing.setBy')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pricing.paidTo')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pricing.notes')}</th>
							</tr>
						</thead>
						<tbody lang="en">
							{#each pricing.feeModel as row (row.line)}
								<tr class="border-t align-top">
									<th scope="row" class="px-3 py-2 text-start font-medium" dir="auto">{row.line}</th>
									<td class="px-3 py-2 text-xs" dir="auto">{@render rich(row.setBy)}</td>
									<td class="px-3 py-2 text-xs" dir="auto">{@render rich(row.paidTo)}</td>
									<td class="px-3 py-2 text-xs" dir="auto">{@render rich(row.notes)}</td>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
			</div>

			<div class="grid gap-3 md:grid-cols-2">
				<div class="rounded-2xl border bg-card p-5 shadow-sm">
					<h3 class="font-semibold">{t('pc.pricing.revenue')}</h3>
					<ul class="mt-3 grid list-disc gap-2 ps-5 text-sm" lang="en" dir="auto">
						{#each pricing.governmentRevenue as item, i (i)}<li>{@render rich(item)}</li>{/each}
					</ul>
				</div>
				<div class="rounded-2xl border bg-card p-5 shadow-sm">
					<h3 class="font-semibold">{t('pc.pricing.principles')}</h3>
					<ul class="mt-3 grid list-disc gap-2 ps-5 text-sm" lang="en" dir="auto">
						{#each pricing.principles as item, i (i)}<li>{@render rich(item)}</li>{/each}
					</ul>
				</div>
			</div>

			<div class="grid gap-2">
				<h3 class="font-semibold">{t('pc.pricing.benchmark')}</h3>
				<div class="overflow-x-auto rounded-2xl border bg-card shadow-sm">
					<table class="w-full min-w-[48rem] text-sm">
						<thead class="bg-muted/60 text-xs text-muted-foreground">
							<tr>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pricing.programme')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pricing.fee')}</th>
								<th class="px-3 py-2 text-end font-medium">{t('pc.pricing.validity')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pricing.perYear')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pricing.source')}</th>
								<th class="px-3 py-2 text-start font-medium">{t('pc.pg.confidence')}</th>
							</tr>
						</thead>
						<tbody>
							{#each pricing.benchmarkFees as row (row.programme)}
								<tr class="border-t align-top">
									<th scope="row" class="px-3 py-2 text-start font-medium" lang="en" dir="auto">{row.programme}</th>
									<td class="px-3 py-2 text-xs" lang="en" dir="auto">{@render rich(row.fee)}</td>
									<td class="px-3 py-2 text-end text-xs tabular-nums">{row.validityYears ? t('pc.pricing.years', { count: row.validityYears }) : '–'}</td>
									<td class="px-3 py-2 text-xs" lang="en" dir="auto">{@render rich(row.perYear)}</td>
									<td class="px-3 py-2 text-xs">
										{#if row.source}<a class="inline-flex items-center gap-1 text-primary hover:underline" href={row.source} target="_blank" rel="noopener noreferrer"
												>{t('pc.pricing.open')}<ExternalLink class="size-3" aria-hidden="true" /></a>{/if}
									</td>
									<td class="px-3 py-2 font-mono text-xs"><abbr class="no-underline" title={data.meta.confidence[row.confidence] ?? ''}>{row.confidence}</abbr></td>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
			</div>

			{#if feeBars.length}
				<div class="rounded-2xl border bg-card p-5 shadow-sm">
					<h3 class="font-semibold">{t('pc.pricing.chart')}</h3>
					<p class="text-xs text-muted-foreground">{t('pc.pricing.chartNote')}</p>
					<ol class="mt-4 grid gap-1">
						{#each feeBars as bar (bar.programme)}
							<li class="grid grid-cols-[minmax(7rem,13rem)_1fr_4rem] items-center gap-3 rounded-md px-1 py-0.5 hover:bg-muted/60">
								<span class="truncate text-sm" lang="en" title={bar.programme}>{bar.programme}</span>
								<span class="relative h-4 rounded bg-muted/70" title={`${bar.programme}: USD ${bar.value}`}>
									{#if bar.value > 0}<span class="absolute inset-y-0 start-0 rounded-e bg-primary" style:width={`${(bar.value / feeMax) * 100}%`}></span>{/if}
								</span>
								<span class="text-end text-sm font-medium tabular-nums">{bar.value === 0 ? t('pc.pricing.free') : `USD ${bar.value}`}</span>
							</li>
						{/each}
					</ol>
				</div>
			{/if}

			{#if pricing.sources?.length}
				<p class="text-xs text-muted-foreground"><span>{t('pc.pricing.basis')}:</span> <span lang="en">{pricing.sources.join(' · ')}</span></p>
			{/if}
		</section>
	{/if}

	<footer class="grid gap-2 rounded-2xl border bg-card p-5 text-sm shadow-sm">
		<h2 class="font-semibold">{t('pc.caveats')}</h2>
		<ul class="grid list-disc gap-1 ps-5 text-xs" lang="en" dir="auto">
			{#each data.meta.caveats as caveat, i (i)}<li>{@render rich(caveat)}</li>{/each}
		</ul>
		<p class="text-xs text-muted-foreground">{t('pc.footer.sources')}</p>
		{#if data.meta.publicContent}<p class="text-xs text-muted-foreground" lang="en">{data.meta.publicContent}</p>{/if}
	</footer>
</div>
