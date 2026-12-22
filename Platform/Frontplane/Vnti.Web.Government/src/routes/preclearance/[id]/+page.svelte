<script lang="ts">
	import EditorHeader from '#lib/EditorHeader.svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import { selectClass } from '@vnti/ui/select.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import { cn } from '@vnti/ui/utils';
	import Label from '@vnti/ui/label.svelte';
	import { untrack } from 'svelte';
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { LayoutList, Save, Send, CheckCheck, Undo2, BookOpenText, Paperclip, Receipt, Repeat, Eye, Plus, Trash2, ChevronUp, ChevronDown, Workflow, Languages, Star, X, ListChecks, FormInput, CreditCard, ExternalLink } from '@lucide/svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Tabs from '@vnti/ui/tabs.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import RichTextView from '@vnti/ui/rich-text.svelte';
	import { COMMON_LANGUAGES, dirOf, isLanguageTag, languageName } from '@vnti/ui/content-languages';
	import RichEditor from '#lib/content/RichEditor.svelte';
	import { MEDIA_TYPES, contentLanguages, pick, tidy, type AttachmentRequirement, type FaqItem, type EntryType, type FeeLine, type LocalText, type Question, type RichText, type ServiceDefinition } from '#lib/services.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));

	const version = $derived(data.version);
	const editable = $derived(version.status === 'Draft');
	// The editor changes the definition as designed, so workflow blocks stay blocks (ADR-038).
	const parsed = untrack(() => JSON.parse(data.version.designJson ?? data.version.definitionJson) as ServiceDefinition);
	let definition = $state<ServiceDefinition>({
		...parsed,
		defaultLanguage: parsed.defaultLanguage || 'en',
		fees: (parsed.fees ?? []).map((f) => ({ ...f, labels: { ...(f.labels ?? {}) }, description: { ...(f.description ?? {}) } })),
		entryTypes: (parsed.entryTypes ?? []).map((e) => ({ ...e, label: { ...e.label }, description: { ...(e.description ?? {}) }, nationalities: [...(e.nationalities ?? [])] })),
		attachments: (parsed.attachments ?? []).map((a) => ({ ...a, label: { ...a.label }, hint: { ...(a.hint ?? {}) }, mediaTypes: a.mediaTypes ?? [] })),
		questions: (parsed.questions ?? []).map((q) => ({ ...q, labels: { ...(q.labels ?? {}) }, hint: { ...(q.hint ?? {}) } })),
		lookups: Object.fromEntries(Object.entries(parsed.lookups ?? {}).map(([k, options]) => [k, options.map((o) => ({ ...o, label: { ...o.label } }))])),
		content: {
			summary: { ...(parsed.content?.summary ?? {}) },
			eligibility: { ...(parsed.content?.eligibility ?? {}) },
			howToApply: { ...(parsed.content?.howToApply ?? {}) },
			processing: { ...(parsed.content?.processing ?? {}) },
			faq: (parsed.content?.faq ?? []).map((q) => ({ question: { ...q.question }, answer: { ...q.answer } }))
		}
	});
	// ADR-040 amendment: content in any number of languages; one is the default and must always be filled.
	let languages = $state<string[]>(untrack(() => contentLanguages(definition)));
	let active = $state(untrack(() => definition.defaultLanguage || 'en'));
	let adding = $state('');
	const main = $derived(definition.defaultLanguage || 'en');
	const uiLocale = $derived(page.data.locale as string);
	const lname = (l: string) => languageName(l, uiLocale);
	let name = $state(untrack(() => data.version.name));
	let tab = $state('content');
	let previewLanguage = $state(untrack(() => parsed.defaultLanguage || 'en'));
	let dirty = $state(false);
	let submitOpen = $state(false);
	let returnOpen = $state(false);

	type Content = { summary: LocalText; eligibility: RichText; howToApply: RichText; processing: RichText; faq: FaqItem[] };
	const content = $derived(definition.content as unknown as Content);
	const attachments = $derived(definition.attachments as AttachmentRequirement[]);
	const questions = $derived(definition.questions as Question[]);
	const lookups = $derived(definition.lookups as Record<string, { code: string; label: LocalText }[]>);
	let newLookup = $state('');
	// ADR-059: the form each nationality fills in when it adds this country, and whether adding it takes a payment.
	if (!definition.forms) definition.forms = [];
	const forms = $derived(definition.forms as { code: string; nationalities?: string[] | null }[]);
	const formName = (code: string) => {
		const found = data.forms.find((x) => x.code === code);
		return found ? pick(found.name, uiLocale) || code : null;
	};
	function addForm() {
		const free = data.forms.find((x) => !forms.some((f) => f.code === x.code));
		if (!free) return;
		forms.push({ code: free.code, nationalities: forms.some((f) => !f.nationalities?.length) ? ['SYR'] : [] });
		touch();
	}
	const nationalityText = (f: { nationalities?: string[] | null }) => (f.nationalities ?? []).join(', ');
	function setNationalities(f: { nationalities?: string[] | null }, v: string) {
		f.nationalities = v.split(/[\s,]+/).map((x) => x.trim().toUpperCase()).filter(Boolean);
		touch();
	}
	// ADR-042: the question label field holds the default language's text, like fee labels.
	const questionLabel = (q: Question, l: string) => (l === main ? q.label : (q.labels?.[l] ?? ''));
	function setQuestionLabel(q: Question, l: string, v: string) {
		if (l === main) q.label = v;
		else q.labels = { ...(q.labels ?? {}), [l]: v };
		touch();
	}
	function addQuestion() {
		questions.push({ id: `question-${questions.length + 1}`, label: '', labels: {}, hint: {}, kind: 'text', required: true, lookup: null });
		touch();
	}
	function addLookup(name: string) {
		const key = name.trim();
		if (!/^[a-z][a-z0-9-]{0,39}$/.test(key) || lookups[key]) return;
		lookups[key] = [{ code: 'option-1', label: {} }];
		newLookup = '';
		touch();
	}
	const serialised = $derived(JSON.stringify(tidy($state.snapshot(definition) as ServiceDefinition)));


	const touch = () => (dirty = true);
	const richSections = ['eligibility', 'howToApply', 'processing'] as const;

	function addLanguage(code: string) {
		const tag = code.trim();
		if (!isLanguageTag(tag) || languages.includes(tag) || languages.length >= 12) return;
		languages = [...languages, tag];
		active = tag;
		adding = '';
	}
	/** Removes a language and everything written in it. The default language cannot be removed. */
	function removeLanguage(code: string) {
		if (code === main) return;
		const drop = (v?: Record<string, unknown> | null) => v && delete v[code];
		[content.summary, content.eligibility, content.howToApply, content.processing].forEach(drop);
		content.faq.forEach((q) => (drop(q.question), drop(q.answer)));
		attachments.forEach((a) => (drop(a.label), drop(a.hint)));
		definition.fees.forEach((f) => (drop(f.labels), drop(f.description)));
		(definition.entryTypes ?? []).forEach((e) => (drop(e.label), drop(e.description)));
		questions.forEach((q) => (drop(q.labels), drop(q.hint)));
		Object.values(lookups).forEach((options) => options.forEach((o) => drop(o.label)));
		languages = languages.filter((l) => l !== code);
		if (active === code) active = main;
		touch();
	}
	function makeDefault(code: string) {
		// The fee label field holds the default language's text; keep the old one as a translation.
		for (const f of definition.fees) {
			f.labels = { ...(f.labels ?? {}), [main]: f.label };
			f.label = f.labels[code] || f.label;
			delete f.labels[code];
		}
		for (const q of questions) {
			q.labels = { ...(q.labels ?? {}), [main]: q.label };
			q.label = q.labels[code] || q.label;
			delete q.labels[code];
		}
		definition.defaultLanguage = code;
		languages = [code, ...languages.filter((l) => l !== code)];
		touch();
	}
	function addFaq() {
		content.faq.push({ question: {}, answer: {} });
		touch();
	}
	function addDocument() {
		attachments.push({ code: `document-${attachments.length + 1}`, label: {}, hint: {}, required: true, mediaTypes: [], maxSizeKb: 2048 });
		touch();
	}
	function addFee() {
		definition.fees.push({ code: `fee-${definition.fees.length + 1}`, label: '', labels: {}, description: {}, amount: 0, appliesWhen: 'always', taxRatePercent: null, exemptNationalities: [] });
		touch();
	}
	function addEntryType() {
		definition.entryTypes = [...(definition.entryTypes ?? []), { code: `entry-${(definition.entryTypes?.length ?? 0) + 1}`, label: {}, description: {}, nationalities: [], fee: 0, entries: 1, stayDays: 30, validDays: 30 }];
		touch();
	}
	const feeLabel = (f: FeeLine, l: string) => (l === main ? f.label : (f.labels?.[l] ?? ''));
	function setFeeLabel(f: FeeLine, l: string, v: string) {
		if (l === main) f.label = v;
		else f.labels = { ...(f.labels ?? {}), [l]: v };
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
	const input = inputClass;
	const area = textareaClass;
</script>

{#snippet field(label: string, value: LocalText, multiline: boolean, max: number)}
	<label class="grid gap-1.5">
		<span class="flex items-center gap-2 text-sm font-medium">{label}<span class="text-xs font-normal text-muted-foreground">{lname(active)}</span></span>
		{#if multiline}
			<textarea class={area} dir={dirOf(active)} lang={active} maxlength={max} value={value[active] ?? ''} oninput={(e) => ((value[active] = e.currentTarget.value), touch())} disabled={!editable} placeholder={active !== main ? pick(value, main) : ''}></textarea>
		{:else}
			<input class={input} dir={dirOf(active)} lang={active} maxlength={max} value={value[active] ?? ''} oninput={(e) => ((value[active] = e.currentTarget.value), touch())} disabled={!editable} placeholder={active !== main ? pick(value, main) : ''} />
		{/if}
	</label>
{/snippet}

{#snippet rich(label: string, value: RichText)}
	<div class="grid gap-1.5">
		<span class="flex items-center gap-2 text-sm font-medium">{label}<span class="text-xs font-normal text-muted-foreground">{lname(active)}</span></span>
		{#key active}
			<RichEditor bind:value={value[active]} language={active} {label} {editable} onchange={touch} {t} />
		{/key}
	</div>
{/snippet}

{#snippet languageBar()}
	<div class="flex flex-wrap items-center gap-2 rounded-xl border bg-card p-2">
		<Languages class="ms-1 size-4 text-muted-foreground" />
		{#each languages as l (l)}
			<span class={`inline-flex items-center rounded-lg border text-sm transition ${l === active ? 'border-primary bg-primary/10 text-primary' : 'hover:bg-muted'}`}>
				<button type="button" class="flex min-h-9 items-center gap-1 px-2.5 py-1 md:min-h-8" onclick={() => (active = l)} aria-pressed={l === active}>
					{#if l === main}<Star class="size-3 fill-current" aria-label={t('svc.lang.default')} />{/if}{lname(l)} <code class="text-[10px] opacity-60">{l}</code>
				</button>
				{#if editable && l !== main}
					<button type="button" class="p-2 opacity-60 hover:opacity-100" title={t('svc.lang.makeDefault')} aria-label={t('svc.lang.makeDefault')} onclick={() => makeDefault(l)}><Star class="size-3" /></button>
					<button type="button" class="p-2 opacity-60 hover:opacity-100" title={t('svc.lang.remove')} aria-label={t('svc.lang.remove')} onclick={() => removeLanguage(l)}><X class="size-3" /></button>
				{/if}
			</span>
		{/each}
		{#if editable && languages.length < 12}
			<select class={cn(selectClass, 'w-auto')} bind:value={adding} onchange={() => adding !== 'other' && addLanguage(adding)} aria-label={t('svc.lang.add')}>
				<option value="">{t('svc.lang.add')}</option>
				{#each COMMON_LANGUAGES.filter((l) => !languages.includes(l)) as l (l)}<option value={l}>{lname(l)} ({l})</option>{/each}
				<option value="other">{t('svc.lang.other')}</option>
			</select>
			{#if adding === 'other'}
				<input class={cn(inputClass, 'w-28 font-mono')} placeholder="pt-BR" aria-label={t('svc.lang.code')} onkeydown={(e) => e.key === 'Enter' && (e.preventDefault(), addLanguage(e.currentTarget.value))} />
			{/if}
		{/if}
		<span class="px-2 text-xs text-muted-foreground sm:ms-auto">{t('svc.lang.help', { language: lname(main) })}</span>
	</div>
{/snippet}

<div class="grid gap-4">
	<EditorHeader backHref="/preclearance" backLabel={t('nav.preclearance')} icon={LayoutList} bind:name nameLabel={t('case.name')} {editable} onedit={touch}>
		{#snippet detail()}<code>{version.productCode}</code> v{version.versionNumber} · {f.dateTime(version.createdAt)}{/snippet}
		{#snippet badges()}
			<Badge variant={version.status === 'Published' ? 'success' : version.status === 'Retired' ? 'secondary' : 'warning'}>{status(version.status)}</Badge>
			{#if dirty}<Badge variant="info">{t('svc.unsaved')}</Badge>{/if}
		{/snippet}
		{#snippet actions()}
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
		{/snippet}
	</EditorHeader>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if version.changeNote}<Alert title={t('des.changeNote')}>{version.changeNote}</Alert>{/if}
	{#if !editable}<Alert>{t('svc.readonly')}</Alert>{/if}

	<Tabs
		bind:value={tab}
		items={[
			{ value: 'content', label: t('svc.tab.content'), icon: BookOpenText },
			{ value: 'questions', label: t('svc.tab.questions'), icon: ListChecks },
			{ value: 'forms', label: t('svc.tab.forms'), icon: FormInput },
			{ value: 'documents', label: t('svc.tab.documents'), icon: Paperclip },
			{ value: 'fees', label: t('svc.tab.fees'), icon: Receipt },
			{ value: 'entries', label: t('svc.tab.entries'), icon: Repeat },
			{ value: 'preview', label: t('svc.tab.preview'), icon: Eye }
		]} />

	{#if tab !== 'entries' && tab !== 'preview' && tab !== 'forms'}{@render languageBar()}{/if}

	{#if tab === 'content'}
		<Card class="grid gap-5 p-4 sm:p-5">
			<p class="text-sm text-muted-foreground">{t('svc.content.help')}</p>
			{@render field(t('svc.content.summary'), content.summary, true, 600)}
			{#each richSections as key (key)}
				{@render rich(t(`svc.content.${key}`), content[key])}
			{/each}
			<div class="grid gap-3">
				<div class="flex flex-wrap items-center justify-between gap-2">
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
						{@render field(t('svc.faq.question'), q.question, false, 300)}
						{@render rich(t('svc.faq.answer'), q.answer)}
					</div>
				{:else}
					<p class="text-sm text-muted-foreground">{t('svc.faq.none')}</p>
				{/each}
			</div>
		</Card>
	{:else if tab === 'questions'}
		<!-- ADR-042: the questions the traveller answers, and the lookups choice questions take their answers from. -->
		<Card class="grid gap-4 p-4 sm:p-5">
			<div class="flex flex-wrap items-center gap-3">
				<p class="min-w-56 flex-1 text-sm text-muted-foreground">{t('svc.q.help')}</p>
				{#if editable}<Button size="sm" variant="outline" onclick={addQuestion}><Plus class="size-4" />{t('svc.q.add')}</Button>{/if}
			</div>
			{#each questions as q, i (i)}
				<div class="grid gap-3 rounded-xl border p-4">
					<div class="grid items-end gap-3 sm:flex sm:flex-wrap">
						<Label>{t('svc.q.id')}<input class={cn(input, 'sm:w-44 font-mono')} bind:value={q.id} oninput={touch} disabled={!editable} /></Label>
						<Label>{t('svc.q.kind')}
							<select class={cn(input, 'sm:w-32')} bind:value={q.kind} onchange={touch} disabled={!editable}>
								{#each ['text', 'number', 'date', 'choice'] as k (k)}<option value={k}>{t(`svc.q.kind.${k}`)}</option>{/each}
							</select>
						</Label>
						{#if q.kind === 'choice'}
							<Label>{t('svc.q.lookup')}
								<select class={cn(input, 'sm:w-44')} bind:value={q.lookup} onchange={touch} disabled={!editable}>
									<option value={null}>-</option>
									{#if data.library.length}
										<optgroup label={t('svc.lk.library')}>
											{#each data.library as l (l.code)}<option value={l.code}>{pick(l.name, uiLocale) || l.code} ({l.code})</option>{/each}
										</optgroup>
									{/if}
									{#if Object.keys(lookups).some((k) => !data.library.some((l) => l.code === k))}
										<optgroup label={t('svc.lk.own')}>
											{#each Object.keys(lookups).filter((k) => !data.library.some((l) => l.code === k)) as k (k)}<option value={k}>{k}</option>{/each}
										</optgroup>
									{/if}
								</select>
							</Label>
						{/if}
						<label class="flex min-h-9 items-center gap-2 text-sm"><input type="checkbox" bind:checked={q.required} onchange={touch} disabled={!editable} />{t('svc.docs.required')}</label>
						{#if editable}
							<div class="ms-auto flex">
								<Button size="sm" variant="ghost" onclick={() => move(questions, i, -1)} aria-label={t('svc.up')}><ChevronUp class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => move(questions, i, 1)} aria-label={t('svc.down')}><ChevronDown class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => { questions.splice(i, 1); touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>
							</div>
						{/if}
					</div>
					<label class="grid gap-1.5">
						<span class="flex items-center gap-2 text-sm font-medium">{t('svc.q.label')}<span class="text-xs font-normal text-muted-foreground">{lname(active)}</span></span>
						<input class={input} dir={dirOf(active)} lang={active} maxlength="200" value={questionLabel(q, active)} oninput={(e) => setQuestionLabel(q, active, e.currentTarget.value)} disabled={!editable} placeholder={active !== main ? q.label : ''} />
					</label>
					{@render field(t('svc.docs.hint'), q.hint as LocalText, false, 500)}
				</div>
			{:else}
				<p class="text-sm text-muted-foreground">{t('svc.q.none')}</p>
			{/each}
		</Card>
		<Card class="grid gap-4 p-4 sm:p-5">
			<div class="flex flex-wrap items-center gap-2">
				<div class="min-w-56 flex-1"><div class="font-medium">{t('svc.lk.title')}</div><p class="text-sm text-muted-foreground">{t('svc.lk.help')}</p><p class="text-sm text-muted-foreground">{t('svc.lk.libraryHelp')} <a class="font-medium text-primary hover:underline" href="/lookups">{t('nav.lookups')}</a></p></div>
				{#if editable}
					<input class={cn(input, 'sm:w-44 font-mono')} placeholder="purpose" bind:value={newLookup} aria-label={t('svc.lk.name')} />
					<Button size="sm" variant="outline" onclick={() => addLookup(newLookup)}><Plus class="size-4" />{t('svc.lk.add')}</Button>
				{/if}
			</div>
			{#each Object.entries(lookups) as [k, options] (k)}
				<div class="grid gap-2 rounded-xl border p-4">
					<div class="flex flex-wrap items-center gap-2">
						<code class="font-semibold">{k}</code>
						<span class="text-xs text-muted-foreground">{t('svc.lk.count', { count: options.length })}</span>
						{#if editable}
							<Button size="sm" variant="ghost" class="ms-auto" onclick={() => { options.push({ code: `option-${options.length + 1}`, label: {} }); touch(); }}><Plus class="size-4" />{t('svc.lk.option')}</Button>
							<Button size="sm" variant="ghost" onclick={() => { delete lookups[k]; touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>
						{/if}
					</div>
					{#each options as o, j (j)}
						<div class="grid gap-2 max-sm:rounded-lg max-sm:bg-muted/40 max-sm:p-2 sm:grid-cols-[12rem_minmax(0,1fr)_auto]">
							<input class={cn(input, 'font-mono')} bind:value={o.code} oninput={touch} disabled={!editable} aria-label={t('svc.lk.code')} />
							<input class={input} dir={dirOf(active)} lang={active} maxlength="200" value={o.label[active] ?? ''} oninput={(e) => ((o.label[active] = e.currentTarget.value), touch())} disabled={!editable} placeholder={active !== main ? pick(o.label, main) : lname(active)} />
							{#if editable}<Button size="sm" variant="ghost" onclick={() => { options.splice(j, 1); touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>{/if}
						</div>
					{/each}
				</div>
			{:else}
				<p class="text-sm text-muted-foreground">{t('svc.lk.none')}</p>
			{/each}
		</Card>
	{:else if tab === 'forms'}
		<!-- ADR-059: the form a nationality fills in when it adds this country, and whether a payment is taken. -->
		<Card class="grid gap-3 p-4 sm:p-5">
			<label class="flex items-start gap-3">
				<input type="checkbox" class="mt-1" checked={definition.paymentRequired !== false} onchange={(e) => ((definition.paymentRequired = e.currentTarget.checked ? null : false), touch())} disabled={!editable} />
				<span class="grid gap-0.5">
					<span class="flex items-center gap-2 font-medium"><CreditCard class="size-4 text-primary" />{t('svc.pay.required')}</span>
					<span class="text-sm text-muted-foreground">{definition.paymentRequired === false ? t('svc.pay.offHelp') : t('svc.pay.onHelp')}</span>
				</span>
			</label>
		</Card>
		<Card class="grid gap-4 p-4 sm:p-5">
			<div class="flex flex-wrap items-center gap-3">
				<p class="min-w-56 flex-1 text-sm text-muted-foreground">{t('svc.forms.help')}</p>
				<a class={buttonClass('ghost', 'sm')} href="/forms"><ExternalLink class="size-4" />{t('nav.forms')}</a>
				{#if editable}<Button size="sm" variant="outline" onclick={addForm} disabled={forms.length >= 10 || data.forms.length === forms.length}><Plus class="size-4" />{t('svc.forms.add')}</Button>{/if}
			</div>
			{#if !data.forms.length}<Alert>{t('svc.forms.noLibrary')}</Alert>{/if}
			{#each forms as fm, i (i)}
				<div class="grid gap-3 rounded-xl border p-4 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] sm:items-end">
					<Label>{t('svc.forms.form')}
						<select class={selectClass} required value={fm.code} onchange={(e) => ((fm.code = e.currentTarget.value), touch())} disabled={!editable}>
							{#each data.forms as x (x.code)}<option value={x.code} disabled={x.code !== fm.code && forms.some((o) => o.code === x.code)}>{pick(x.name, uiLocale) || x.code} ({x.code})</option>{/each}
							{#if !formName(fm.code)}<option value={fm.code}>{fm.code} · {t('svc.forms.missing')}</option>{/if}
						</select>
					</Label>
					<Label>{t('svc.forms.nationalities')}
						<input class={cn(input, 'font-mono uppercase')} value={nationalityText(fm)} onchange={(e) => setNationalities(fm, e.currentTarget.value)} placeholder={t('svc.forms.everyoneElse')} disabled={!editable} pattern={'\\s*([A-Za-z]{3}[\\s,]*)*'} title={t('svc.forms.nationalitiesRule')} />
					</Label>
					{#if editable}<Button size="sm" variant="ghost" onclick={() => { forms.splice(i, 1); touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>{/if}
					<p class="text-xs text-muted-foreground sm:col-span-3">
						{#if fm.nationalities?.length}{t('svc.forms.forList', { list: fm.nationalities.join(', ') })}{:else}{t('svc.forms.forOthers')}{/if}
						{#if !formName(fm.code)}<span class="text-destructive"> · {t('svc.forms.missing')}</span>{/if}
					</p>
				</div>
			{:else}
				<p class="text-sm text-muted-foreground">{t('svc.forms.none')}</p>
			{/each}
		</Card>
	{:else if tab === 'documents'}
		<Card class="grid gap-4 p-4 sm:p-5">
			<div class="flex flex-wrap items-center gap-3">
				<p class="min-w-56 flex-1 text-sm text-muted-foreground">{t('svc.docs.help')}</p>
				{#if editable}<Button size="sm" variant="outline" onclick={addDocument} disabled={attachments.length >= 8}><Plus class="size-4" />{t('svc.docs.add')}</Button>{/if}
			</div>
			{#each attachments as a, i (i)}
				<div class="grid gap-3 rounded-xl border p-4">
					<div class="grid items-end gap-3 sm:flex sm:flex-wrap">
						<Label>{t('svc.docs.code')}<input class={cn(input, 'sm:w-48 font-mono')} bind:value={a.code} oninput={touch} disabled={!editable} pattern="[a-z][a-z0-9-]*" /></Label>
						<Label>{t('svc.docs.maxSize')}<input class={cn(input, 'sm:w-28')} type="number" min="50" max="5120" bind:value={a.maxSizeKb} oninput={touch} disabled={!editable} /></Label>
						<label class="flex min-h-9 items-center gap-2 text-sm"><input type="checkbox" bind:checked={a.required} onchange={touch} disabled={!editable} />{t('svc.docs.required')}</label>
						<div class="flex min-h-9 flex-wrap items-center gap-x-4 gap-y-2 text-sm">
							{#each MEDIA_TYPES as m (m.value)}
								<label class="flex items-center gap-1.5"><input type="checkbox" checked={(a.mediaTypes ?? []).includes(m.value)} onchange={() => toggleType(a, m.value)} disabled={!editable} />{m.label}</label>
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
					{@render field(t('svc.docs.label'), a.label, false, 120)}
					{@render field(t('svc.docs.hint'), a.hint as LocalText, false, 500)}
				</div>
			{:else}
				<p class="text-sm text-muted-foreground">{t('svc.docs.none')}</p>
			{/each}
			<Alert>{t('svc.docs.privacy')}</Alert>
		</Card>
	{:else if tab === 'fees'}
		<div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_24rem]">
			<Card class="grid content-start gap-4 p-4 sm:p-5">
				<div class="flex flex-wrap items-center gap-2">
					<Label>{t('svc.currency')}<input class={cn(input, 'sm:w-24 font-mono uppercase')} bind:value={definition.currency} oninput={touch} disabled={!editable} maxlength="3" /></Label>
					<p class="min-w-56 flex-1 text-sm text-muted-foreground">{t('svc.fees.help')}</p>
					{#if editable}<Button size="sm" variant="outline" onclick={addFee}><Plus class="size-4" />{t('svc.fees.add')}</Button>{/if}
				</div>
				{#each definition.fees as fee, i (i)}
					{@const line = fee as FeeLine}
					<div class="grid gap-3 rounded-xl border p-4">
						<div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
							<Label>{t('svc.docs.code')}<input class={cn(input, 'font-mono')} bind:value={line.code} oninput={touch} disabled={!editable} /></Label>
							<Label>{t('svc.fees.amount')}<input class={input} type="number" min="0" step="0.01" bind:value={line.amount} oninput={touch} disabled={!editable} /></Label>
							<Label>{t('svc.fees.when')}
								<select class={input} bind:value={line.appliesWhen} onchange={touch} disabled={!editable}>
									<option value="always">{t('svc.fees.always')}</option>
									<option value="expedited">{t('svc.fees.expedited')}</option>
								</select>
							</Label>
							<Label>{t('svc.fees.tax')}<input class={input} type="number" min="0" max="100" step="0.01" bind:value={line.taxRatePercent} oninput={touch} disabled={!editable} /></Label>
						</div>
						<Label>
							<span>{t('svc.fees.label')} <span class="font-normal text-muted-foreground">{lname(active)}</span></span>
							<input class={input} dir={dirOf(active)} lang={active} maxlength="120" value={feeLabel(line, active)} placeholder={active !== main ? line.label : ''} oninput={(e) => setFeeLabel(line, active, e.currentTarget.value)} disabled={!editable} />
						</Label>
						{@render field(t('svc.fees.description'), line.description as LocalText, true, 500)}
						<div class="flex flex-wrap items-end gap-3">
							<Label class="flex-1">{t('svc.fees.exempt')}
								<input class={cn(input, 'font-mono uppercase')} value={(line.exemptNationalities ?? []).join(', ')} disabled={!editable} placeholder="JAM, TTO"
									onchange={(e) => { line.exemptNationalities = e.currentTarget.value.split(/[\s,]+/).map((x) => x.trim().toUpperCase()).filter(Boolean); touch(); }} />
							</Label>
							{#if editable}
								<Button size="sm" variant="ghost" onclick={() => move(definition.fees, i, -1)} aria-label={t('svc.up')}><ChevronUp class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => move(definition.fees, i, 1)} aria-label={t('svc.down')}><ChevronDown class="size-4" /></Button>
								<Button size="sm" variant="ghost" onclick={() => { definition.fees.splice(i, 1); touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>
							{/if}
						</div>
					</div>
				{/each}
				<!-- ADR-074: entry rights sold at trip time, only to the nationalities listed. The fee is this country's, paid when the traveller asks. -->
				<div class="grid gap-3 border-t pt-4">
					<div class="flex flex-wrap items-center gap-2">
						<div class="min-w-56 flex-1">
							<div class="font-medium">{t('svc.entry.title')}</div>
							<p class="text-sm text-muted-foreground">{t('svc.entry.help')}</p>
						</div>
						{#if editable}<Button size="sm" variant="outline" onclick={addEntryType}><Plus class="size-4" />{t('svc.entry.add')}</Button>{/if}
					</div>
					{#each definition.entryTypes ?? [] as entry, i (i)}
						{@const e = entry as EntryType}
						<div class="grid gap-3 rounded-xl border p-4">
							<div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
								<Label>{t('svc.docs.code')}<input class={cn(input, 'font-mono')} bind:value={e.code} oninput={touch} disabled={!editable} /></Label>
								<Label>{t('svc.entry.fee')}<input class={input} type="number" min="0" step="0.01" bind:value={e.fee} oninput={touch} disabled={!editable} /></Label>
								<Label>{t('svc.entry.entries')}<input class={input} type="number" min="1" max="99" bind:value={e.entries} oninput={touch} disabled={!editable} placeholder={t('svc.entry.unlimited')} /></Label>
								<Label>{t('svc.entry.stay')}<input class={input} type="number" min="1" max="365" bind:value={e.stayDays} oninput={touch} disabled={!editable} /></Label>
								<Label>{t('svc.entry.valid')}<input class={input} type="number" min="1" max="3650" bind:value={e.validDays} oninput={touch} disabled={!editable} placeholder={t('svc.entry.untilCard')} /></Label>
							</div>
							{@render field(t('svc.entry.label'), e.label, false, 120)}
							{@render field(t('svc.fees.description'), (e.description ?? {}) as LocalText, true, 500)}
							<div class="flex flex-wrap items-end gap-3">
								<Label class="flex-1">{t('svc.entry.nationalities')}
									<input class={cn(input, 'font-mono uppercase')} value={(e.nationalities ?? []).join(', ')} disabled={!editable} placeholder="JOR, SYR"
										onchange={(ev) => { e.nationalities = ev.currentTarget.value.split(/[\s,]+/).map((x) => x.trim().toUpperCase()).filter(Boolean); touch(); }} />
								</Label>
								{#if editable}
									<Button size="sm" variant="ghost" onclick={() => { definition.entryTypes?.splice(i, 1); touch(); }} aria-label={t('svc.remove')}><Trash2 class="size-4" /></Button>
								{/if}
							</div>
						</div>
					{:else}
						<p class="text-sm text-muted-foreground">{t('svc.entry.none')}</p>
					{/each}
				</div>
				<div class="flex flex-wrap gap-4 rounded-xl bg-muted/50 p-3 text-sm">
					<span>{t('svc.fees.draftStandard')}: <strong>{f.money(draftTotal('always'), definition.currency || 'USD')}</strong></span>
					<span>{t('svc.fees.draftExpedited')}: <strong>{f.money(draftTotal('expedited'), definition.currency || 'USD')}</strong></span>
				</div>
			</Card>
			<Card class="grid content-start gap-3 self-start p-4 sm:p-5 xl:sticky xl:top-20">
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
		<Card class="grid gap-5 p-4 sm:p-5">
			<p class="text-sm text-muted-foreground">{t('svc.entries.help')}</p>
			<div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
				<Label>{t('svc.entries')}
					<select class={input} disabled={!editable} value={definition.maxEntries ? 'limited' : 'multiple'}
						onchange={(e) => { definition.maxEntries = e.currentTarget.value === 'limited' ? 1 : null; touch(); }}>
						<option value="multiple">{t('svc.entries.multiple')}</option>
						<option value="limited">{t('svc.entries.limited')}</option>
					</select>
				</Label>
				{#if definition.maxEntries}
					<Label>{t('svc.entries.max')}<input class={input} type="number" min="1" max="999" bind:value={definition.maxEntries} oninput={touch} disabled={!editable} /></Label>
				{/if}
				<Label>{t('svc.validity')}<input class={input} type="number" min="1" bind:value={definition.validityDays} oninput={touch} disabled={!editable} /></Label>
				<Label>{t('svc.maxStay')}<input class={input} type="number" min="1" bind:value={definition.maxStayDays} oninput={touch} disabled={!editable} /></Label>
			</div>
			<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={definition.expediteAvailable} onchange={touch} disabled={!editable} />{t('svc.expedite')}</label>
			<Alert>{t('svc.entries.border')}</Alert>
		</Card>
	{:else}
		<div class="grid gap-3 animate-enter">
			<div class="flex flex-wrap items-center gap-2">
				<p class="min-w-56 flex-1 text-sm text-muted-foreground">{t('svc.preview.help')}</p>
				{#each languages as l (l)}
					<Button size="sm" variant={previewLanguage === l ? 'default' : 'outline'} onclick={() => (previewLanguage = l)}>{languageName(l, l)}</Button>
				{/each}
			</div>
			{@render preview(previewLanguage)}
		</div>
	{/if}
</div>

{#snippet feeTable(b: NonNullable<typeof data.fees>)}
	<table class="w-full text-sm">
		<tbody>
			{#each b.lines as l (l.code)}
				<tr class="border-b">
					<td class="py-1.5">
						<div>{active === main ? l.label : (l.labels?.[active] ?? l.label)}</div>
						<div class="text-xs text-muted-foreground">
							{l.appliesWhen === 'expedited' ? t('svc.fees.expedited') : t('svc.fees.always')}
							{#if l.taxRatePercent}· {t('svc.fees.taxIncluded', { rate: l.taxRatePercent, amount: f.money(l.taxIncluded, b.currency) })}{/if}
							{#if l.exemptNationalities.length}· {t('svc.fees.exemptShort', { list: l.exemptNationalities.join(', ') })}{/if}
						</div>
						{#if pick(l.description, active, main)}<div class="text-xs text-muted-foreground">{pick(l.description, active, main)}</div>{/if}
						{#if l.accountCode}<div class="font-mono text-[11px] text-muted-foreground">{l.accountCode}</div>{/if}
					</td>
					<td class="py-1.5 text-end font-mono">{f.money(l.amount, b.currency)}</td>
				</tr>
			{/each}
			{#if b.platformLine}
				<tr class="border-b text-muted-foreground">
					<td class="py-1.5">
						<div>{b.platformLine.label} <Badge variant="info">{t('svc.fees.platform')}</Badge></div>
						{#if b.platformExpeditedAmount !== null}<div class="text-xs">{t('svc.fees.expedited')}: {f.money(b.platformExpeditedAmount, b.currency)}</div>{/if}
					</td>
					<td class="py-1.5 text-end font-mono">{f.money(b.platformLine.amount, b.currency)}</td>
				</tr>
			{:else if b.platformNotApplied}
				<tr><td colspan="2" class="py-1.5 text-xs text-muted-foreground">{t('svc.fees.platformNot', { reason: b.platformNotApplied })}</td></tr>
			{/if}
		</tbody>
		<tfoot>
			<tr><td class="pt-2 font-medium">{t('svc.fees.standardTotal')}</td><td class="pt-2 text-end font-mono font-semibold">{f.money(b.standard.total, b.currency)}</td></tr>
			<tr><td class="font-medium">{t('svc.fees.expeditedTotal')}</td><td class="text-end font-mono font-semibold">{b.expedited ? f.money(b.expedited.total, b.currency) : t('svc.fees.noExpedite')}</td></tr>
		</tfoot>
	</table>
{/snippet}

{#snippet preview(lang: string)}
	<!-- The traveller portal's labels stay in its own languages; the content is shown in the language chosen. -->
	{@const L = i18n(lang === 'ar' || lang === 'en' ? lang : (uiLocale as 'en' | 'ar'))}
	{@const tx = (v: LocalText | null | undefined) => pick(v, lang, main) ?? ''}
	<Card class="grid gap-5 p-4 sm:p-6" dir={dirOf(lang)} lang={lang}>
		<div>
			<div class="text-xl font-semibold">{name}</div>
			<p class="text-sm text-muted-foreground">{tx(content.summary) || definition.description}</p>
		</div>
		<div class="grid gap-2 sm:grid-cols-3">
			<div class="rounded-lg border p-3"><div class="text-xs text-muted-foreground">{L.t('svc.entries')}</div><div class="font-medium">{definition.maxEntries ? L.t('svc.entries.count', { count: definition.maxEntries }) : L.t('svc.entries.multiple')}</div></div>
			<div class="rounded-lg border p-3"><div class="text-xs text-muted-foreground">{L.t('svc.validity')}</div><div class="font-medium">{L.t('svc.days', { count: definition.validityDays })}</div></div>
			<div class="rounded-lg border p-3"><div class="text-xs text-muted-foreground">{L.t('svc.maxStay')}</div><div class="font-medium">{L.t('svc.days', { count: definition.maxStayDays })}</div></div>
		</div>
		{#each richSections as key (key)}
			{@const doc = pick(content[key], lang, main)}
			{#if doc}
				<section><h3 class="mb-1 font-medium">{L.t(`svc.content.${key}`)}</h3><RichTextView {doc} class="text-sm" /></section>
			{/if}
		{/each}
		{#if attachments.length}
			<section>
				<h3 class="mb-2 font-medium">{L.t('svc.tab.documents')}</h3>
				<ul class="grid gap-2">
					{#each attachments as a (a.code)}
						<li class="flex items-start gap-2 rounded-lg border p-2 text-sm">
							<Paperclip class="mt-0.5 size-4 shrink-0 text-muted-foreground" />
							<div class="flex-1"><div>{tx(a.label) || a.code}</div>{#if tx(a.hint)}<div class="text-xs text-muted-foreground">{tx(a.hint)}</div>{/if}</div>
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
					<li class="border-b py-1">
						<div class="flex justify-between gap-2"><span class="min-w-0">{lang === main ? l.label : l.labels?.[lang] || l.label}{#if l.appliesWhen === 'expedited'} <Badge variant="secondary">{L.t('svc.fees.expedited')}</Badge>{/if}</span><span class="font-mono" dir="ltr">{L.f.money(Number(l.amount) || 0, definition.currency || 'USD')}</span></div>
						{#if tx(l.description)}<div class="text-xs text-muted-foreground">{tx(l.description)}</div>{/if}
					</li>
				{/each}
			</ul>
		</section>
		{#if content.faq.length}
			<section class="grid gap-2">
				<h3 class="font-medium">{L.t('svc.faq')}</h3>
				{#each content.faq as q, i (i)}
					<details class="rounded-lg border p-3 text-sm"><summary class="cursor-pointer font-medium">{tx(q.question)}</summary><RichTextView doc={pick(q.answer, lang, main)} class="mt-2 text-muted-foreground" /></details>
				{/each}
			</section>
		{/if}
	</Card>
{/snippet}

<Dialog bind:open={submitOpen} title={t('prod.submit')}>
	<form method="POST" action="?/submit" class="grid gap-4" use:enhance={() => async ({ update }) => { submitOpen = false; await update(); }}>
		<Label>{t('des.changeNote')}<textarea name="changeNote" class={area} placeholder={t('des.changeNotePlaceholder')} required></textarea></Label>
		<Button type="submit"><Send class="size-4" />{t('prod.submit')}</Button>
	</form>
</Dialog>
<Dialog bind:open={returnOpen} title={t('prod.return')}>
	<form method="POST" action="?/return" class="grid gap-4" use:enhance={() => async ({ update }) => { returnOpen = false; await update(); }}>
		<Label>{t('common.reason')}<textarea name="reason" class={area} required></textarea></Label>
		<Button type="submit" variant="outline"><Undo2 class="size-4" />{t('prod.return')}</Button>
	</form>
</Dialog>
