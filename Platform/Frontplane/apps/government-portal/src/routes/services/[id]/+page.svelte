<script lang="ts">
	import { untrack } from 'svelte';
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { ArrowLeft, Save, Send, CheckCheck, Undo2, BookOpenText, Paperclip, Receipt, Repeat, Eye, Plus, Trash2, ChevronUp, ChevronDown, Workflow } from '@lucide/svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Tabs from '@vnti/ui/tabs.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import { MEDIA_TYPES, text, tidy, type AttachmentRequirement, type FeeLine, type LocalText, type ServiceContent, type ServiceDefinition } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));

	const version = $derived(data.version);
	const editable = $derived(version.status === 'Draft');
	const blank = (): LocalText => ({ en: '', ar: '' });
	const fill = (v: LocalText | null | undefined): LocalText => ({ en: v?.en ?? '', ar: v?.ar ?? '' });

	// The editor changes the definition as designed, so workflow blocks stay blocks (ADR-038).
	const parsed = untrack(() => JSON.parse(data.version.designJson ?? data.version.definitionJson) as ServiceDefinition);
	let definition = $state<ServiceDefinition>({
		...parsed,
		fees: parsed.fees ?? [],
		attachments: (parsed.attachments ?? []).map((a) => ({ ...a, label: fill(a.label), hint: fill(a.hint), mediaTypes: a.mediaTypes ?? [] })),
		content: {
			summary: fill(parsed.content?.summary),
			eligibility: fill(parsed.content?.eligibility),
			howToApply: fill(parsed.content?.howToApply),
			processing: fill(parsed.content?.processing),
			faq: (parsed.content?.faq ?? []).map((q) => ({ question: fill(q.question), answer: fill(q.answer) }))
		}
	});
	let name = $state(untrack(() => data.version.name));
	let tab = $state('content');
	let previewLocale = $state<'en' | 'ar'>('en');
	let dirty = $state(false);
	let submitOpen = $state(false);
	let returnOpen = $state(false);

	const content = $derived(definition.content as Required<ServiceContent> & { faq: { question: LocalText; answer: LocalText }[] });
	const attachments = $derived(definition.attachments as AttachmentRequirement[]);
	const serialised = $derived(JSON.stringify(tidy($state.snapshot(definition) as ServiceDefinition)));

	$effect(() => {
		if (form?.done) {
			toast.success(form.done);
			dirty = false;
		}
	});

	const touch = () => (dirty = true);
	const sections = ['summary', 'eligibility', 'howToApply', 'processing'] as const;

	function addFaq() {
		content.faq.push({ question: blank(), answer: blank() });
		touch();
	}
	function addDocument() {
		attachments.push({ code: `document-${attachments.length + 1}`, label: blank(), hint: blank(), required: true, mediaTypes: [], maxSizeKb: 2048 });
		touch();
	}
	function addFee() {
		definition.fees.push({ code: `fee-${definition.fees.length + 1}`, label: '', labelAr: '', description: '', amount: 0, appliesWhen: 'always', taxRatePercent: null, exemptNationalities: [] });
		touch();
	}
	function move<T>(list: T[], i: number, by: number) {
		const j = i + by;
		if (j < 0 || j >= list.length) return;
		[list[i], list[j]] = [list[j], list[i]];
		touch();
	}
	function toggleType(a: AttachmentRequirement, type: string) {
		const types = a.mediaTypes ?? [];
		a.mediaTypes = types.includes(type) ? types.filter((x) => x !== type) : [...types, type];
		touch();
	}
	const draftTotal = (when: 'always' | 'expedited') =>
		definition.fees.filter((x) => x.appliesWhen === 'always' || when === 'expedited').reduce((sum, x) => sum + (Number(x.amount) || 0), 0);
	const breakdown = $derived(data.fees);
	const input = 'h-9 w-full rounded-md border bg-background px-2 text-sm disabled:opacity-70';
	const area = 'min-h-20 w-full rounded-md border bg-background p-2 text-sm disabled:opacity-70';
</script>

{#snippet bilingual(label: string, value: LocalText, multiline: boolean, help?: string)}
	<div class="grid gap-1.5">
		<span class="text-sm font-medium">{label}</span>
		{#if help}<span class="text-xs text-muted-foreground">{help}</span>{/if}
		<div class="grid gap-2 md:grid-cols-2">
			{#if multiline}
				<textarea class={area} bind:value={value.en} oninput={touch} disabled={!editable} placeholder="English" aria-label={`${label} (English)`}></textarea>
				<textarea class={area} dir="rtl" bind:value={value.ar} oninput={touch} disabled={!editable} placeholder="العربية" aria-label={`${label} (العربية)`}></textarea>
			{:else}
				<input class={input} bind:value={value.en} oninput={touch} disabled={!editable} placeholder="English" aria-label={`${label} (English)`} />
				<input class={input} dir="rtl" bind:value={value.ar} oninput={touch} disabled={!editable} placeholder="العربية" aria-label={`${label} (العربية)`} />
			{/if}
		</div>
	</div>
{/snippet}

<div class="grid gap-4">
	<div class="flex flex-wrap items-center gap-3">
		<a class={buttonClass('ghost', 'sm')} href="/services" aria-label={t('nav.services')}><ArrowLeft class="size-4 rtl:rotate-180" /></a>
		<div class="grid min-w-0">
			{#if editable}
				<input class="w-[min(36rem,55vw)] rounded-md bg-transparent text-lg font-semibold outline-none focus:ring-2 focus:ring-ring" bind:value={name} oninput={touch} aria-label={t('case.name')} />
			{:else}
				<span class="text-lg font-semibold">{name}</span>
			{/if}
			<span class="text-xs text-muted-foreground"><code>{version.productCode}</code> v{version.versionNumber} · {f.dateTime(version.createdAt)}</span>
		</div>
		<Badge variant={version.status === 'Published' ? 'success' : version.status === 'Retired' ? 'secondary' : 'warning'}>{status(version.status)}</Badge>
		{#if dirty}<Badge variant="info">{t('svc.unsaved')}</Badge>{/if}
		<div class="ms-auto flex flex-wrap gap-2">
			<a class={buttonClass('outline', 'sm')} href={`/workflows/${version.id}`}><Workflow class="size-4" />{t('nav.workflows')}</a>
			{#if editable}
				<form method="POST" action="?/save" use:enhance={() => async ({ update }) => update({ reset: false })}>
					<input type="hidden" name="name" value={name} />
					<input type="hidden" name="definition" value={serialised} />
					<Button size="sm" variant="outline" type="submit" disabled={!dirty}><Save class="size-4" />{t('prod.save')}</Button>
				</form>
				<Button size="sm" onclick={() => (submitOpen = true)} disabled={dirty}><Send class="size-4" />{t('prod.submit')}</Button>
			{:else if version.status === 'AwaitingApproval'}
				{#if version.submittedBy === data.me}
					<span class="self-center text-xs text-muted-foreground">{t('prod.waiting')}</span>
				{:else}
					<form method="POST" action="?/approve" use:enhance><Button size="sm" type="submit"><CheckCheck class="size-4" />{t('prod.approve')}</Button></form>
					<Button size="sm" variant="outline" onclick={() => (returnOpen = true)}><Undo2 class="size-4" />{t('prod.return')}</Button>
				{/if}
			{/if}
		</div>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if version.changeNote}<Alert title={t('des.changeNote')}>{version.changeNote}</Alert>{/if}
	{#if !editable}<Alert>{t('svc.readonly')}</Alert>{/if}

	<Tabs
		bind:value={tab}
		items={[
			{ value: 'content', label: t('svc.tab.content'), icon: BookOpenText },
			{ value: 'documents', label: t('svc.tab.documents'), icon: Paperclip },
			{ value: 'fees', label: t('svc.tab.fees'), icon: Receipt },
			{ value: 'entries', label: t('svc.tab.entries'), icon: Repeat },
			{ value: 'preview', label: t('svc.tab.preview'), icon: Eye }
		]} />

	{#if tab === 'content'}
		<Card class="grid gap-5 p-5 animate-enter">
			<p class="text-sm text-muted-foreground">{t('svc.content.help')}</p>
			{#each sections as key (key)}
				{@render bilingual(t(`svc.content.${key}`), content[key] as LocalText, true)}
			{/each}
			<div class="grid gap-3">
				<div class="flex items-center justify-between">
					<span class="text-sm font-medium">{t('svc.faq')}</span>
					{#if editable}<Button size="sm" variant="outline" onclick={addFaq}><Plus class="size-4" />{t('svc.faq.add')}</Button>{/if}
				</div>
				{#each content.faq as q, i (i)}
					<div class="grid gap-3 rounded-xl border p-3">
						<div class="flex items-center gap-1">
							<span class="text-xs text-muted-foreground">#{i + 1}</span>
							{#if editable}
								<Button size="sm" variant="ghost" class="ms-auto" onclick={() => move(content.faq, i, -1)} aria-label={t('svc.up')}><ChevronUp class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => move(content.faq, i, 1)} aria-label={t('svc.down')}><ChevronDown class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => { content.faq.splice(i, 1); touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>
							{/if}
						</div>
						{@render bilingual(t('svc.faq.question'), q.question, false)}
						{@render bilingual(t('svc.faq.answer'), q.answer, true)}
					</div>
				{:else}
					<p class="text-sm text-muted-foreground">{t('svc.faq.none')}</p>
				{/each}
			</div>
		</Card>
	{:else if tab === 'documents'}
		<Card class="grid gap-4 p-5 animate-enter">
			<div class="flex flex-wrap items-center gap-2">
				<p class="flex-1 text-sm text-muted-foreground">{t('svc.docs.help')}</p>
				{#if editable}<Button size="sm" variant="outline" onclick={addDocument} disabled={attachments.length >= 8}><Plus class="size-4" />{t('svc.docs.add')}</Button>{/if}
			</div>
			{#each attachments as a, i (i)}
				<div class="grid gap-3 rounded-xl border p-4">
					<div class="flex flex-wrap items-end gap-3">
						<label class="grid gap-1 text-xs font-medium">{t('svc.docs.code')}<input class="{input} w-48 font-mono" bind:value={a.code} oninput={touch} disabled={!editable} pattern="[a-z][a-z0-9-]*" /></label>
						<label class="grid gap-1 text-xs font-medium">{t('svc.docs.maxSize')}<input class="{input} w-28" type="number" min="50" max="5120" bind:value={a.maxSizeKb} oninput={touch} disabled={!editable} /></label>
						<label class="flex h-9 items-center gap-2 text-sm"><input type="checkbox" bind:checked={a.required} onchange={touch} disabled={!editable} />{t('svc.docs.required')}</label>
						<div class="flex h-9 items-center gap-3 text-sm">
							{#each MEDIA_TYPES as m (m.value)}
								<label class="flex items-center gap-1"><input type="checkbox" checked={(a.mediaTypes ?? []).includes(m.value)} onchange={() => toggleType(a, m.value)} disabled={!editable} />{m.label}</label>
							{/each}
						</div>
						{#if editable}
							<div class="ms-auto flex">
								<Button size="sm" variant="ghost" onclick={() => move(attachments, i, -1)} aria-label={t('svc.up')}><ChevronUp class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => move(attachments, i, 1)} aria-label={t('svc.down')}><ChevronDown class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => { attachments.splice(i, 1); touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>
							</div>
						{/if}
					</div>
					<p class="text-xs text-muted-foreground">{t('svc.docs.typesHelp')}</p>
					{@render bilingual(t('svc.docs.label'), a.label, false)}
					{@render bilingual(t('svc.docs.hint'), a.hint as LocalText, false)}
				</div>
			{:else}
				<p class="text-sm text-muted-foreground">{t('svc.docs.none')}</p>
			{/each}
			<Alert>{t('svc.docs.privacy')}</Alert>
		</Card>
	{:else if tab === 'fees'}
		<div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_24rem]">
			<Card class="grid content-start gap-4 p-5 animate-enter">
				<div class="flex flex-wrap items-center gap-2">
					<label class="grid gap-1 text-xs font-medium">{t('svc.currency')}<input class="{input} w-24 font-mono uppercase" bind:value={definition.currency} oninput={touch} disabled={!editable} maxlength="3" /></label>
					<p class="flex-1 text-sm text-muted-foreground">{t('svc.fees.help')}</p>
					{#if editable}<Button size="sm" variant="outline" onclick={addFee}><Plus class="size-4" />{t('svc.fees.add')}</Button>{/if}
				</div>
				{#each definition.fees as fee, i (i)}
					{@const line = fee as FeeLine}
					<div class="grid gap-3 rounded-xl border p-4">
						<div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
							<label class="grid gap-1 text-xs font-medium">{t('svc.docs.code')}<input class="{input} font-mono" bind:value={line.code} oninput={touch} disabled={!editable} /></label>
							<label class="grid gap-1 text-xs font-medium">{t('svc.fees.amount')}<input class={input} type="number" min="0" step="0.01" bind:value={line.amount} oninput={touch} disabled={!editable} /></label>
							<label class="grid gap-1 text-xs font-medium">{t('svc.fees.when')}
								<select class={input} bind:value={line.appliesWhen} onchange={touch} disabled={!editable}>
									<option value="always">{t('svc.fees.always')}</option>
									<option value="expedited">{t('svc.fees.expedited')}</option>
								</select>
							</label>
							<label class="grid gap-1 text-xs font-medium">{t('svc.fees.tax')}<input class={input} type="number" min="0" max="100" step="0.01" bind:value={line.taxRatePercent} oninput={touch} disabled={!editable} /></label>
						</div>
						<div class="grid gap-3 md:grid-cols-2">
							<label class="grid gap-1 text-xs font-medium">{t('svc.fees.label')}<input class={input} bind:value={line.label} oninput={touch} disabled={!editable} /></label>
							<label class="grid gap-1 text-xs font-medium">{t('svc.fees.labelAr')}<input class={input} dir="rtl" bind:value={line.labelAr} oninput={touch} disabled={!editable} /></label>
						</div>
						<label class="grid gap-1 text-xs font-medium">{t('svc.fees.description')}<textarea class={area} bind:value={line.description} oninput={touch} disabled={!editable}></textarea></label>
						<div class="flex flex-wrap items-end gap-3">
							<label class="grid flex-1 gap-1 text-xs font-medium">{t('svc.fees.exempt')}
								<input class="{input} font-mono uppercase" value={(line.exemptNationalities ?? []).join(', ')} disabled={!editable} placeholder="JAM, TTO"
									onchange={(e) => { line.exemptNationalities = e.currentTarget.value.split(/[\s,]+/).map((x) => x.trim().toUpperCase()).filter(Boolean); touch(); }} />
							</label>
							{#if editable}
								<Button size="sm" variant="ghost" onclick={() => move(definition.fees, i, -1)} aria-label={t('svc.up')}><ChevronUp class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => move(definition.fees, i, 1)} aria-label={t('svc.down')}><ChevronDown class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => { definition.fees.splice(i, 1); touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>
							{/if}
						</div>
					</div>
				{/each}
				<div class="flex flex-wrap gap-4 rounded-xl bg-muted/50 p-3 text-sm">
					<span>{t('svc.fees.draftStandard')}: <strong>{f.money(draftTotal('always'), definition.currency || 'USD')}</strong></span>
					<span>{t('svc.fees.draftExpedited')}: <strong>{f.money(draftTotal('expedited'), definition.currency || 'USD')}</strong></span>
				</div>
			</Card>
			<Card class="grid content-start gap-3 self-start p-5 animate-enter xl:sticky xl:top-20">
				<div class="font-semibold">{t('svc.breakdown')}</div>
				<p class="text-xs text-muted-foreground">{t('svc.breakdown.help')}</p>
				{#if breakdown}
					{@render feeTable(breakdown)}
				{:else}
					<p class="text-sm text-muted-foreground">{t('svc.breakdown.none')}</p>
				{/if}
			</Card>
		</div>
	{:else if tab === 'entries'}
		<Card class="grid gap-5 p-5 animate-enter">
			<p class="text-sm text-muted-foreground">{t('svc.entries.help')}</p>
			<div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
				<label class="grid gap-1 text-xs font-medium">{t('svc.entries')}
					<select class={input} disabled={!editable} value={definition.maxEntries ? 'limited' : 'multiple'}
						onchange={(e) => { definition.maxEntries = e.currentTarget.value === 'limited' ? 1 : null; touch(); }}>
						<option value="multiple">{t('svc.entries.multiple')}</option>
						<option value="limited">{t('svc.entries.limited')}</option>
					</select>
				</label>
				{#if definition.maxEntries}
					<label class="grid gap-1 text-xs font-medium">{t('svc.entries.max')}<input class={input} type="number" min="1" max="999" bind:value={definition.maxEntries} oninput={touch} disabled={!editable} /></label>
				{/if}
				<label class="grid gap-1 text-xs font-medium">{t('svc.validity')}<input class={input} type="number" min="1" bind:value={definition.validityDays} oninput={touch} disabled={!editable} /></label>
				<label class="grid gap-1 text-xs font-medium">{t('svc.maxStay')}<input class={input} type="number" min="1" bind:value={definition.maxStayDays} oninput={touch} disabled={!editable} /></label>
			</div>
			<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={definition.expediteAvailable} onchange={touch} disabled={!editable} />{t('svc.expedite')}</label>
			<Alert>{t('svc.entries.border')}</Alert>
		</Card>
	{:else}
		<div class="grid gap-3 animate-enter">
			<div class="flex items-center gap-2">
				<p class="flex-1 text-sm text-muted-foreground">{t('svc.preview.help')}</p>
				<Button size="sm" variant={previewLocale === 'en' ? 'default' : 'outline'} onclick={() => (previewLocale = 'en')}>English</Button>
				<Button size="sm" variant={previewLocale === 'ar' ? 'default' : 'outline'} onclick={() => (previewLocale = 'ar')}>العربية</Button>
			</div>
			{@render preview(previewLocale)}
		</div>
	{/if}
</div>

{#snippet feeTable(b: NonNullable<typeof data.fees>)}
	<table class="w-full text-sm">
		<tbody>
			{#each b.lines as l (l.code)}
				<tr class="border-b">
					<td class="py-1.5">
						<div>{l.label}</div>
						<div class="text-xs text-muted-foreground">
							{l.appliesWhen === 'expedited' ? t('svc.fees.expedited') : t('svc.fees.always')}
							{#if l.taxRatePercent}· {t('svc.fees.taxIncluded', { rate: l.taxRatePercent, amount: f.money(l.taxIncluded, b.currency) })}{/if}
							{#if l.exemptNationalities.length}· {t('svc.fees.exemptShort', { list: l.exemptNationalities.join(', ') })}{/if}
						</div>
					</td>
					<td class="py-1.5 text-end font-mono">{f.money(l.amount, b.currency)}</td>
				</tr>
			{/each}
			{#if b.platformLine}
				<tr class="border-b text-muted-foreground">
					<td class="py-1.5">{b.platformLine.label} <Badge variant="info">{t('svc.fees.platform')}</Badge></td>
					<td class="py-1.5 text-end font-mono">{f.money(b.platformLine.amount, b.currency)}</td>
				</tr>
			{:else if b.platformNotApplied}
				<tr><td colspan="2" class="py-1.5 text-xs text-muted-foreground">{t('svc.fees.platformNot', { reason: b.platformNotApplied })}</td></tr>
			{/if}
		</tbody>
		<tfoot>
			<tr><td class="pt-2 font-medium">{t('svc.fees.standardTotal')}</td><td class="pt-2 text-end font-mono font-semibold">{f.money(b.standard.total, b.currency)}</td></tr>
			{#if b.expedited}
				<tr><td class="font-medium">{t('svc.fees.expeditedTotal')}</td><td class="text-end font-mono font-semibold">{f.money(b.expedited.total, b.currency)}</td></tr>
			{/if}
		</tfoot>
	</table>
{/snippet}

{#snippet preview(lang: 'en' | 'ar')}
	{@const L = i18n(lang)}
	<Card class="grid gap-5 p-6" dir={L.dir} lang={lang}>
		<div>
			<div class="text-xl font-semibold">{name}</div>
			<p class="text-sm text-muted-foreground">{text(content.summary, lang) || definition.description}</p>
		</div>
		<div class="grid gap-2 sm:grid-cols-3">
			<div class="rounded-lg border p-3"><div class="text-xs text-muted-foreground">{L.t('svc.entries')}</div><div class="font-medium">{definition.maxEntries ? L.t('svc.entries.count', { count: definition.maxEntries }) : L.t('svc.entries.multiple')}</div></div>
			<div class="rounded-lg border p-3"><div class="text-xs text-muted-foreground">{L.t('svc.validity')}</div><div class="font-medium">{L.t('svc.days', { count: definition.validityDays })}</div></div>
			<div class="rounded-lg border p-3"><div class="text-xs text-muted-foreground">{L.t('svc.maxStay')}</div><div class="font-medium">{L.t('svc.days', { count: definition.maxStayDays })}</div></div>
		</div>
		{#each sections.slice(1) as key (key)}
			{#if text(content[key], lang)}
				<section><h3 class="mb-1 font-medium">{L.t(`svc.content.${key}`)}</h3><p class="whitespace-pre-line text-sm">{text(content[key], lang)}</p></section>
			{/if}
		{/each}
		{#if attachments.length}
			<section>
				<h3 class="mb-2 font-medium">{L.t('svc.tab.documents')}</h3>
				<ul class="grid gap-2">
					{#each attachments as a (a.code)}
						<li class="flex items-start gap-2 rounded-lg border p-2 text-sm">
							<Paperclip class="mt-0.5 size-4 shrink-0 text-muted-foreground" />
							<div class="flex-1"><div>{text(a.label, lang) || a.code}</div>{#if text(a.hint, lang)}<div class="text-xs text-muted-foreground">{text(a.hint, lang)}</div>{/if}</div>
							<Badge variant={a.required ? 'warning' : 'secondary'}>{a.required ? L.t('svc.docs.required') : L.t('svc.docs.optional')}</Badge>
						</li>
					{/each}
				</ul>
			</section>
		{/if}
		<section>
			<h3 class="mb-2 font-medium">{L.t('svc.tab.fees')}</h3>
			<ul class="grid gap-1 text-sm">
				{#each definition.fees as l (l.code)}
					<li class="flex justify-between gap-2 border-b py-1"><span>{lang === 'ar' && l.labelAr ? l.labelAr : l.label}{#if l.appliesWhen === 'expedited'} <Badge variant="secondary">{L.t('svc.fees.expedited')}</Badge>{/if}</span><span class="font-mono">{L.f.money(Number(l.amount) || 0, definition.currency || 'USD')}</span></li>
				{/each}
			</ul>
		</section>
		{#if content.faq.length}
			<section class="grid gap-2">
				<h3 class="font-medium">{L.t('svc.faq')}</h3>
				{#each content.faq as q, i (i)}
					<details class="rounded-lg border p-3 text-sm"><summary class="cursor-pointer font-medium">{text(q.question, lang)}</summary><p class="mt-2 whitespace-pre-line text-muted-foreground">{text(q.answer, lang)}</p></details>
				{/each}
			</section>
		{/if}
	</Card>
{/snippet}

<Dialog bind:open={submitOpen} title={t('prod.submit')}>
	<form method="POST" action="?/submit" class="grid gap-3" use:enhance={() => async ({ update }) => { submitOpen = false; await update(); }}>
		<textarea name="changeNote" class={area} placeholder={t('des.changeNotePlaceholder')} required></textarea>
		<Button type="submit"><Send class="size-4" />{t('prod.submit')}</Button>
	</form>
</Dialog>
<Dialog bind:open={returnOpen} title={t('prod.return')}>
	<form method="POST" action="?/return" class="grid gap-3" use:enhance={() => async ({ update }) => { returnOpen = false; await update(); }}>
		<textarea name="reason" class={area} required></textarea>
		<Button type="submit" variant="outline"><Undo2 class="size-4" />{t('prod.return')}</Button>
	</form>
</Dialog>
