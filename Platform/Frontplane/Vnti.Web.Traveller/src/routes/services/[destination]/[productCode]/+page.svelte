<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import FlagRibbon from '@vnti/ui/flag-ribbon.svelte';
	import { brandingStyle } from '@vnti/ui/branding';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import { LayoutList, Paperclip, Repeat, CalendarClock, Hourglass, Receipt, CircleHelp } from '@lucide/svelte';
	import RichTextView from '@vnti/ui/rich-text.svelte';
	import { dirOf, languageName, pick, pickedLanguage } from '@vnti/ui/content-languages';
	import { untrack } from 'svelte';
	import { Languages } from '@lucide/svelte';
	import { text, feeLabel, indicativeTotal, typeNames, contentLanguagesOf, defaultLanguageOf } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, n, country, locale } = $derived(i18n(data.locale));
	const item = $derived(data.item);
	const p = $derived(item.publication);
	const c = $derived(p.content ?? {});
	const sections = ['eligibility', 'howToApply', 'processing'] as const;
	let expedited = $state(false);
	// ADR-040: content may exist in more languages than the portal's interface; the reader can switch.
	const languages = $derived(contentLanguagesOf(item));
	const main = $derived(defaultLanguageOf(item));
	let lang = $state(untrack(() => (contentLanguagesOf(data.item).includes(data.locale) ? data.locale : defaultLanguageOf(data.item))));
	const tx = (v: Record<string, string> | null | undefined) => text(v, lang, main);
</script>

<div class="grid gap-4" style={brandingStyle(data.colours, item.destination, data.theme === 'dark' ? 'dark' : 'light')}>
	<FlagRibbon class="-mb-3 h-1.5 rounded-full" />
	<PageHeader title={item.name} icon={LayoutList} backHref="/services" backLabel={t('svc.title')}>
		{#snippet badges()}
			<Badge variant="outline">{country(item.destination)}</Badge>
			{#if p.kind === 'laneEnrolment'}<Badge variant="outline">{t('apply.laneEnrolment')}</Badge>{/if}
		{/snippet}
		{#snippet actions()}{#if data.account}<Button href="/apply">{t('svc.apply')}</Button>{:else}<Button href="/start">{t('svc.registerToApply')}</Button>{/if}{/snippet}
	</PageHeader>
	<div class="grid gap-3">
			<p class="max-w-3xl text-muted-foreground" lang={pickedLanguage(c.summary, lang, main)} dir={dirOf(pickedLanguage(c.summary, lang, main))}>{tx(c.summary) || p.description}</p>
			{#if languages.length > 1}
				<div class="flex flex-wrap items-center gap-1.5 text-sm" role="group" aria-label={t('svc.contentLanguage')}>
					<Languages class="size-4 text-muted-foreground" />
					{#each languages as l (l)}
						<button type="button" class={`inline-flex min-h-9 items-center rounded-md border bg-card px-2.5 text-xs font-medium transition-colors md:min-h-8 ${l === lang ? 'border-primary bg-primary/10 text-primary' : 'hover:bg-muted'}`} aria-pressed={l === lang} lang={l} onclick={() => (lang = l)}>{languageName(l, l)}</button>
					{/each}
				</div>
			{/if}
	</div>

	<div class="grid grid-cols-2 gap-3 sm:gap-4 lg:grid-cols-4">
		<div class="rounded-xl border bg-card p-3 shadow-soft sm:p-4"><div class="flex items-center gap-1.5 text-xs text-muted-foreground"><Repeat class="size-3.5 shrink-0" />{t('svc.entries')}</div><div class="mt-1 font-semibold">{p.maxEntries ? n('svc.entries.count', p.maxEntries) : t('svc.entries.multiple')}</div></div>
		<div class="rounded-xl border bg-card p-3 shadow-soft sm:p-4"><div class="flex items-center gap-1.5 text-xs text-muted-foreground"><CalendarClock class="size-3.5 shrink-0" />{t('svc.validity')}</div><div class="mt-1 font-semibold">{t('svc.days', { count: p.validityDays })}</div></div>
		<div class="rounded-xl border bg-card p-3 shadow-soft sm:p-4"><div class="flex items-center gap-1.5 text-xs text-muted-foreground"><Hourglass class="size-3.5 shrink-0" />{t('svc.maxStay')}</div><div class="mt-1 font-semibold">{t('svc.days', { count: p.maxStayDays })}</div></div>
		<div class="rounded-xl border bg-card p-3 shadow-soft sm:p-4"><div class="flex items-center gap-1.5 text-xs text-muted-foreground"><Receipt class="size-3.5 shrink-0" />{t('svc.fee')}</div><div class="mt-1 font-semibold">{indicativeTotal(item, false) > 0 ? f.money(indicativeTotal(item, false), p.currency) : t('svc.noFee')}</div></div>
	</div>

	<div class="grid gap-4 lg:grid-cols-[minmax(0,1fr)_22rem]">
		<div class="grid content-start gap-4">
			{#each sections as key (key)}
				{@const doc = pick(c[key], lang, main)}
				{#if doc}
					{@const shown = pickedLanguage(c[key], lang, main)}
					<section class="animate-enter"><h2 class="mb-1 font-semibold">{t(`svc.content.${key}`)}</h2><RichTextView {doc} class="text-sm leading-relaxed" lang={shown} dir={dirOf(shown)} /></section>
				{/if}
			{/each}
			{#if p.targets?.standardHours || p.targets?.expeditedHours}
				<p class="text-sm text-muted-foreground">{t('svc.targets', { standard: p.targets?.standardHours ?? '-', expedited: p.targets?.expeditedHours ?? '-' })}</p>
			{/if}

			<section class="grid gap-2">
				<h2 class="font-semibold">{t('svc.documents')}</h2>
				{#if p.attachments?.length}
					<ul class="grid gap-2">
						{#each p.attachments as a (a.code)}
							<li class="flex items-start gap-3 rounded-lg border bg-card p-3 text-sm">
								<Paperclip class="mt-0.5 size-4 shrink-0 text-muted-foreground" />
								<div class="min-w-0 flex-1">
									<div class="font-medium">{tx(a.label) || a.code}</div>
									{#if tx(a.hint)}<div class="text-xs text-muted-foreground">{tx(a.hint)}</div>{/if}
									<div class="text-xs text-muted-foreground">{t('svc.fileRule', { types: typeNames(a), size: Math.round(a.maxSizeKb / 1024 * 10) / 10 })}</div>
								</div>
								<Badge variant={a.required ? 'warning' : 'secondary'}>{a.required ? t('svc.required') : t('svc.optional')}</Badge>
							</li>
						{/each}
					</ul>
					<p class="text-xs text-muted-foreground">{t('svc.documentsPrivacy', { country: country(item.destination) })}</p>
				{:else}
					<p class="text-sm text-muted-foreground">{t('svc.noDocuments')}</p>
				{/if}
			</section>

			{#if c.faq?.length}
				<section class="grid gap-2">
					<h2 class="flex items-center gap-2 font-semibold"><CircleHelp class="size-4" />{t('svc.faq')}</h2>
					{#each c.faq as q, i (i)}
						{@const shown = pickedLanguage(q.answer, lang, main)}
						<details class="rounded-xl border bg-card p-3 text-sm" lang={shown} dir={dirOf(shown)}><summary class="cursor-pointer font-medium">{tx(q.question)}</summary><RichTextView doc={pick(q.answer, lang, main)} class="mt-2 text-muted-foreground" /></details>
					{/each}
				</section>
			{/if}
		</div>

		<Card class="grid h-fit gap-3 p-4 sm:p-4 lg:sticky lg:top-22">
			<h2 class="font-semibold">{t('svc.fees', { currency: p.currency })}</h2>
			<!-- ADR-074: the one application fee goes to the country that holds the profile; most destinations charge nothing here. -->
			{#if indicativeTotal(item, true) > 0}
				{#if p.expediteAvailable}
					<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={expedited} />{t('apply.expedite')}</label>
				{/if}
				<ul class="grid gap-2 text-sm">
					{#each p.fees as fee (fee.code)}
						<li class:opacity-50={fee.appliesWhen === 'expedited' && !expedited}>
							<div class="flex justify-between gap-3"><span class="min-w-0">{feeLabel(fee, lang)}{fee.appliesWhen === 'expedited' ? ` ${t('apply.ifExpedited')}` : ''}</span><span class="font-mono">{f.money(fee.amount, p.currency)}</span></div>
							{#if tx(fee.description)}<div class="text-xs text-muted-foreground">{tx(fee.description)}</div>{/if}
							{#if fee.taxRatePercent}<div class="text-xs text-muted-foreground">{t('svc.taxIncluded', { rate: fee.taxRatePercent })}</div>{/if}
							{#if fee.exemptNationalities?.length}<div class="text-xs text-muted-foreground">{t('svc.exempt', { list: fee.exemptNationalities.join(', ') })}</div>{/if}
						</li>
					{/each}
					{#if p.platformFee}
						<li class="flex justify-between gap-3 text-muted-foreground"><span class="min-w-0">{p.platformFee.label}</span><span class="font-mono">{f.money(expedited && p.platformFee.expeditedAmount !== null ? p.platformFee.expeditedAmount : p.platformFee.amount, p.currency)}</span></li>
					{/if}
				</ul>
				<div class="flex justify-between border-t pt-2 font-semibold"><span>{t('apply.total')}</span><span>{f.money(indicativeTotal(item, expedited), p.currency)}</span></div>
			{:else}
				<p class="text-sm">{t('svc.noFeeLong')}</p>
			{/if}
			<p class="text-xs text-muted-foreground">{t('svc.feeNote')}</p>
		</Card>
	</div>
</div>
