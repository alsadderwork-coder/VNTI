<script lang="ts">
	import Button from '@vnti/ui/button.svelte';
	import { countryName } from '@vnti/ui/i18n';
	import { ArrowRight, ArrowUpRight, BadgeCheck, ChevronDown, Globe2, Eye, FileDown, Info, Scale, ShieldCheck, Sparkles, UserPen } from '@lucide/svelte';
	import PassCard from '#lib/ui/PassCard.svelte';
	import { byDestination } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import { local } from '#lib/shared-content.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, n, country, locale } = $derived(i18n(data.locale));
	const destinations = $derived(byDestination(data.catalogue, country, locale));
	const name = $derived(countryName(data.locale));
	// ADR-051 decision 1: the first step is always choosing a nationality.
	const steps = ['nationality', 'profile', 'apply', 'decide'] as const;
	const control = [
		{ key: 'home.control.p1', icon: Eye },
		{ key: 'home.control.p2', icon: FileDown },
		{ key: 'home.control.p3', icon: UserPen }
	] as const;
	// ADR-053: one service per member country; its validity is shown on the country's card.
	const validity = (d: (typeof destinations)[number]) => d.services[0]?.publication.validityDays ?? null;
	// ADR-073: the operator's shared content replaces the built-in hero and steps and adds notices and questions; without it the built-in text stays.
	const shared = $derived(data.shared);
	const heroTitle = $derived(local(shared?.hero?.title, data.locale) || t('home.title'));
	const heroLead = $derived(local(shared?.hero?.subtitle, data.locale) || t('home.lead'));
	const sharedSteps = $derived((shared?.steps ?? []).map((s) => ({ title: local(s.title, data.locale), text: local(s.text, data.locale) })).filter((s) => s.title));
	const notices = $derived((shared?.notices ?? []).map((n) => ({ title: local(n.title, data.locale), text: local(n.text, data.locale), level: n.level })).filter((n) => n.title));
	const questions = $derived((shared?.questions ?? []).map((q) => ({ q: local(q.question, data.locale), a: local(q.answer, data.locale) })).filter((q) => q.q && q.a));
</script>

{#if notices.length}
	<div class="mt-3 grid gap-2" role="region" aria-label={t('home.notices')}>
		{#each notices as notice, i (i)}
			<div class={['flex items-start gap-3 rounded-2xl border px-4 py-3 text-sm', notice.level === 'warning' ? 'border-amber-400/50 bg-amber-400/10' : 'bg-card']}>
				<Info class={['mt-0.5 size-4 shrink-0', notice.level === 'warning' ? 'text-amber-500' : 'text-primary']} />
				<p><span class="font-semibold">{notice.title}</span>{#if notice.text}<span class="text-muted-foreground"> · {notice.text}</span>{/if}</p>
			</div>
		{/each}
	</div>
{/if}

<!-- Hero: the aurora panel, the promise and the first step, with the pass as the picture. -->
<section class="brand-panel aurora mt-3 grid items-center gap-6 rounded-[2rem] px-5 pt-7 pb-6 sm:px-10 sm:pt-9 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,0.95fr)] lg:gap-5 lg:px-14 lg:pt-12 lg:pb-12">
	<div class="stagger">
		<p class="inline-flex items-center gap-2 rounded-full border bg-white/8 px-3 py-1 text-xs font-medium text-muted-foreground backdrop-blur"><Sparkles class="size-3.5 text-amber-300" />{t('home.eyebrow')}</p>
		<h1 class="display mt-5 whitespace-pre-line"><span class="text-glow">{heroTitle}</span></h1>
		<p class="mt-4 max-w-[34em] text-pretty text-muted-foreground sm:text-lg">{heroLead}</p>
		<form method="GET" action="/start" class="mt-5 max-w-lg rounded-[1.5rem] border bg-white/8 p-2 shadow-[0_20px_50px_-20px_rgb(0_0_0/0.6)] backdrop-blur-md">
			<label for="citizen" class="block px-3 pt-2 text-sm font-semibold">{t('start.title')}</label>
			<p class="px-3 pb-2 text-xs text-pretty text-muted-foreground">{t('home.start.lead')}</p>
			<div class="flex flex-col gap-2 sm:flex-row">
				<select id="citizen" name="citizen" required class="min-h-12 w-full min-w-0 rounded-full border border-white/25 bg-white/10 px-4 text-[0.9375rem] outline-none transition-colors hover:bg-white/15 focus-visible:ring-[3px] focus-visible:ring-ring/60">
					<option value="" disabled selected>{t('home.start.placeholder')}</option>
					{#each data.members as m (m.country)}
						<option value={m.country}>{name(m.country)}</option>
					{/each}
					<option value="other">{t('start.other')}</option>
				</select>
				<Button type="submit" size="lg" class="min-h-12 shrink-0 px-6">{t('home.start.continue')}<ArrowRight class="rtl:rotate-180" /></Button>
			</div>
		</form>
		<div class="mt-5 flex flex-wrap gap-x-8 gap-y-3 text-sm">
			<div class="flex items-center gap-2"><Globe2 class="size-4.5 text-cyan-300" /><span class="font-semibold">{n('home.stat.countries', destinations.length || data.members.length)}</span></div>
			<div class="flex items-center gap-2 text-muted-foreground"><BadgeCheck class="size-4.5 text-emerald-300" />{t('home.stat.one')}</div>
			<div class="flex items-center gap-2 text-muted-foreground"><Scale class="size-4.5 text-sky-300" />{t('home.stat.decide')}</div>
		</div>
	</div>
	<div class="relative mx-auto w-full max-w-lg py-5 lg:py-0">
		<div class="absolute inset-x-10 top-10 -bottom-4 rounded-[1.5rem] bg-white/6 ring-1 ring-white/10 rotate-6" aria-hidden="true"></div>
		<PassCard class="relative animate-float" title={t('pass.title')} subtitle={t('pass.subtitle')} holder={t('pass.sampleHolder')} number="VNTI 0000 0000 0000" validUntil={t('pass.sample')} countries={destinations.map((d) => ({ code: d.code }))} />
		<div class="absolute -bottom-3 start-2 flex items-center gap-2 rounded-full bg-white px-3.5 py-2 text-xs font-semibold text-slate-900 shadow-lg animate-enter sm:-start-4" style="animation-delay: 300ms">
			<ShieldCheck class="size-4 text-emerald-600" />{t('home.chip.verified')}
		</div>
	</div>
</section>

<!-- Member countries: one card each, the one pre-clearance service with its price and validity. -->
{#if destinations.length}
	<section class="reveal px-1 pt-10 sm:px-4 sm:pt-14" aria-labelledby="countries">
		<div class="flex flex-wrap items-end justify-between gap-4">
			<div class="max-w-2xl">
				<p class="eyebrow">{t('home.countries.eyebrow')}</p>
				<h2 id="countries" class="headline mt-3">{t('home.countries.title')}</h2>
				<p class="mt-3 text-pretty text-muted-foreground">{t('home.countries.lead')}</p>
			</div>
			<Button variant="outline" href="/services">{t('home.countries.all')}<ArrowRight class="rtl:rotate-180" /></Button>
		</div>
		<div class="mt-5 grid gap-3 sm:grid-cols-2 sm:gap-4 lg:grid-cols-[repeat(auto-fit,minmax(15rem,1fr))]">
			{#each destinations as d, i (d.code)}
				<a href={`/services#${d.code}`} class="group lift relative flex min-h-52 flex-col justify-between gap-4 overflow-hidden rounded-[1.5rem] border bg-card p-4 shadow-soft hover:border-primary/40">
					<div aria-hidden="true" class="pointer-events-none absolute -end-16 -top-16 size-48 rounded-full opacity-0 blur-2xl transition-opacity duration-500 group-hover:opacity-100" style="background: radial-gradient(circle, color-mix(in oklab, var(--aurora-{['a', 'b', 'c'][i % 3]}) 35%, transparent), transparent 70%)"></div>
					<div class="flex items-start justify-between gap-3">
						<span class="flex size-12 items-center justify-center rounded-2xl bg-gradient-to-br from-[#0b1d4a] to-[#1d4ed8] font-mono text-sm font-semibold tracking-wider text-white shadow-soft">{d.code}</span>
						<span class="flex size-10 items-center justify-center rounded-full border text-muted-foreground transition-all duration-300 group-hover:border-primary group-hover:bg-primary group-hover:text-primary-foreground"><ArrowUpRight class="size-5 rtl:-scale-x-100" /></span>
					</div>
					<div>
						<h3 class="text-2xl leading-tight font-semibold tracking-tight">{d.name}</h3>
						<p class="mt-1 text-sm text-muted-foreground">{t('pass.title')} · {t('svc.entries.multiple')}</p>
						<div class="mt-4 flex flex-wrap items-center gap-2 text-sm">
							<span class="rounded-full bg-muted px-3 py-1 font-medium">{d.from.amount > 0 ? t('svc.from', { amount: f.money(d.from.amount, d.from.currency) }) : t('svc.noFee')}</span>
							{#if validity(d)}<span class="rounded-full bg-muted px-3 py-1 text-muted-foreground">{t('svc.validity')} {t('svc.days', { count: validity(d) ?? 0 })}</span>{/if}
						</div>
					</div>
				</a>
			{/each}
		</div>
	</section>
{/if}

<!-- How it works: four numbered steps on one line. -->
<section class="reveal px-1 pt-10 sm:px-4 sm:pt-14" aria-labelledby="how">
	<p class="eyebrow">{t('home.how.eyebrow')}</p>
	<h2 id="how" class="headline mt-3">{t('home.how')}</h2>
	<ol class="relative mt-5 grid gap-4 md:grid-cols-2 xl:grid-cols-4">
		{#each sharedSteps.length ? sharedSteps : steps.map((step) => ({ title: t(`home.how.${step}`), text: t(`home.how.${step}.text`) })) as step, i (i)}
			<li class="relative rounded-[1.5rem] border bg-card p-4 shadow-soft">
				<span class="flex size-10 items-center justify-center rounded-full bg-gradient-to-br from-primary to-cyan-500 text-sm font-semibold text-white shadow-[0_8px_20px_-6px] shadow-primary/60">{i + 1}</span>
				<h3 class="mt-5 text-lg leading-snug font-semibold">{step.title}</h3>
				{#if step.text}<p class="mt-2 text-sm text-pretty text-muted-foreground">{step.text}</p>{/if}
			</li>
		{/each}
	</ol>
</section>

<!-- ADR-073: questions and answers from the operator's shared content, when it has any. -->
{#if questions.length}
	<section class="reveal px-1 pt-10 sm:px-4 sm:pt-14" aria-labelledby="faq">
		<p class="eyebrow">{t('home.faq.eyebrow')}</p>
		<h2 id="faq" class="headline mt-3">{t('home.faq')}</h2>
		<div class="mt-5 grid gap-2">
			{#each questions as item, i (i)}
				<details class="group rounded-2xl border bg-card px-5 py-4 shadow-soft">
					<summary class="flex cursor-pointer list-none items-center justify-between gap-4 font-medium">{item.q}<ChevronDown class="size-4 shrink-0 transition-transform group-open:rotate-180" /></summary>
					<p class="mt-3 text-sm whitespace-pre-line text-pretty text-muted-foreground">{item.a}</p>
				</details>
			{/each}
		</div>
	</section>
{/if}

<!-- Data control: the traveller's rights, on a calm panel. -->
<section class="reveal mt-10 px-1 sm:mt-14 sm:px-4" aria-labelledby="control">
	<div class="grid gap-5 rounded-[2rem] border bg-card p-4 shadow-soft sm:p-6 lg:grid-cols-[1fr_1.2fr] lg:items-center">
		<div>
			<p class="eyebrow">{t('home.control.eyebrow')}</p>
			<h2 id="control" class="headline mt-3">{t('home.control')}</h2>
			<p class="mt-3 text-pretty text-muted-foreground">{t('home.control.text')}</p>
		</div>
		<ul class="grid gap-3 sm:grid-cols-3">
			{#each control as c (c.key)}
				{@const Icon = c.icon}
				<li class="rounded-2xl bg-muted p-4">
					<Icon class="size-5 text-primary" />
					<p class="mt-4 text-sm font-medium text-pretty">{t(c.key)}</p>
				</li>
			{/each}
		</ul>
	</div>
</section>
