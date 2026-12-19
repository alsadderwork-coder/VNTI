<script lang="ts">
	import { Blocks, Plus, Pencil, Send, CheckCheck, Undo2, Copy } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { activityIcons, COUNTRY_ACTIVITY_ICONS, type ActivityVersion, type CatalogueEntry } from '#lib/designer/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	const locale = $derived(page.data.locale as 'en' | 'ar');
	const CATEGORIES = ['http', 'notification', 'document', 'additionalInformation'] as const;

	let open = $state(false);
	let editing = $state<ActivityVersion | null>(null);
	let category = $state<string>('document');
	let filter = $state<string>('all');
	let noteFor = $state<{ id: string; action: 'submit' | 'return' } | null>(null);

	const codes = $derived([...new Set(data.catalogue.country.map((a) => a.code))]);
	const builtIn = $derived(data.catalogue.builtIn.filter((a) => filter === 'all' || filter === 'operational'));
	const visibleCodes = $derived(codes.filter((c) => filter === 'all' || data.catalogue.country.find((a) => a.code === c)?.category === filter));

	function startNew() {
		editing = null;
		category = 'document';
		open = true;
	}
	function startEdit(v: ActivityVersion) {
		editing = v;
		category = v.category;
		open = true;
	}
	const b = $derived(editing?.body);
</script>

{#snippet chip(entry: Pick<CatalogueEntry, 'icon' | 'colour'>)}
	{@const Icon = activityIcons[entry.icon] ?? activityIcons.activity}
	<span class="grid size-9 shrink-0 place-items-center rounded-lg text-white shadow-sm" style={`background:${entry.colour}`}><Icon class="size-4.5" /></span>
{/snippet}

<div class="grid gap-6">
	<PageHeader title={t('nav.activities')} subtitle={t('act.description')} icon={Blocks}>
		{#snippet actions()}<Button size="sm" onclick={startNew}><Plus class="size-4" />{t('act.new')}</Button>{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<div class="flex flex-wrap gap-1.5" role="tablist" aria-label={t('act.category')}>
		{#each ['all', 'operational', ...CATEGORIES] as c (c)}
			<button type="button" role="tab" aria-selected={filter === c} class="rounded-full border px-3 py-1 text-xs font-medium transition-colors {filter === c ? 'border-primary bg-primary text-primary-foreground' : 'hover:bg-muted'}" onclick={() => (filter = c)}>{t(`act.cat.${c}`)}</button>
		{/each}
	</div>

	{#if visibleCodes.length}
		<section class="grid gap-3">
			<h2 class="text-sm font-semibold text-muted-foreground">{t('act.countryActivities')}</h2>
			<div class="grid gap-4 stagger md:grid-cols-2 xl:grid-cols-3">
				{#each visibleCodes as code (code)}
					{@const versions = data.catalogue.country.filter((a) => a.code === code).sort((x, y) => y.versionNumber - x.versionNumber)}
					{@const latest = versions[0]}
					<Card class="grid gap-3 p-4 sm:p-5">
						<div class="flex items-start gap-3">
							{@render chip(latest.body)}
							<div class="min-w-0">
								<div class="font-semibold">{latest.body.name[locale]}</div>
								<code class="text-xs text-muted-foreground" dir="ltr">{code}</code>
							</div>
							<Badge variant="secondary" class="ms-auto">{t(`act.cat.${latest.category}`)}</Badge>
						</div>
						{#if latest.body.description?.[locale]}<p class="text-sm text-muted-foreground">{latest.body.description[locale]}</p>{/if}
						<div class="flex flex-wrap gap-1.5 text-xs">
							{#each latest.body.appliesTo as s (s)}<Badge variant="outline">{t(`act.scope.${s}`)}</Badge>{/each}
							{#if latest.body.autoProcess}<Badge variant="outline">{t('act.autoProcess')}</Badge>{/if}
						</div>
						<div class="grid gap-1.5">
							{#each versions.slice(0, 3) as v (v.id)}
								<div class="flex min-h-10 flex-wrap items-center gap-2 rounded-lg border px-3 py-1.5 text-sm">
									<span class="font-mono text-xs">v{v.versionNumber}</span>
									<Badge variant={v.status === 'Published' ? 'success' : v.status === 'Retired' ? 'secondary' : 'warning'}>{status(v.status)}</Badge>
									<span class="truncate text-xs text-muted-foreground">{v.changeNote ?? f.dateTime(v.createdAt)}</span>
									<span class="ms-auto flex gap-1">
										{#if v.status === 'Draft'}
											<Button size="sm" variant="ghost" onclick={() => startEdit(v)} aria-label={t('act.edit')}><Pencil class="size-3.5" /></Button>
											<Button size="sm" variant="ghost" onclick={() => (noteFor = { id: v.id, action: 'submit' })} aria-label={t('act.submit')}><Send class="size-3.5" /></Button>
										{:else if v.status === 'AwaitingApproval'}
											{#if v.submittedBy !== data.me}
												<form method="POST" action="?/approve"><input type="hidden" name="id" value={v.id} /><Button size="sm" variant="ghost" type="submit" aria-label={t('act.publish')}><CheckCheck class="size-3.5" /></Button></form>
											{/if}
											<Button size="sm" variant="ghost" onclick={() => (noteFor = { id: v.id, action: 'return' })} aria-label={t('act.return')}><Undo2 class="size-3.5" /></Button>
										{:else if v.status === 'Published' && v === latest}
											<form method="POST" action="?/newVersion"><input type="hidden" name="from" value={v.id} /><Button size="sm" variant="ghost" type="submit" aria-label={t('prod.newVersion')}><Copy class="size-3.5" /></Button></form>
										{/if}
									</span>
								</div>
							{/each}
						</div>
					</Card>
				{/each}
			</div>
		</section>
	{:else if filter !== 'operational'}
		<EmptyState icon={Blocks} title={t('act.empty')} description={t('act.emptyHelp')} />
	{/if}

	{#if builtIn.length}
		<section class="grid gap-3">
			<h2 class="text-sm font-semibold text-muted-foreground">{t('act.builtIn')}</h2>
			<div class="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
				{#each builtIn as a (a.code)}
					<Card class="flex items-start gap-3 p-4">
						{@render chip(a)}
						<div class="grid min-w-0 gap-1">
							<div class="font-medium">{a.name[locale]}</div>
							<p class="text-xs text-muted-foreground">{a.description?.[locale]}</p>
							<div class="flex flex-wrap gap-1.5 text-xs">
								<code class="rounded bg-muted px-1.5" dir="ltr">{a.code}</code>
								{#each a.appliesTo as s (s)}<Badge variant="outline">{t(`act.scope.${s}`)}</Badge>{/each}
								{#if a.waits}<Badge variant="outline">{t('act.waits')}</Badge>{/if}
							</div>
						</div>
					</Card>
				{/each}
			</div>
		</section>
	{/if}
</div>

<Dialog bind:open title={editing ? t('act.editTitle', { code: editing.code }) : t('act.new')} description={t('act.newHelp')} class="max-w-2xl">
	<form method="POST" action="?/save" class="grid gap-4 sm:grid-cols-2" onsubmit={() => (open = false)}>
		{#if editing}
			<input type="hidden" name="id" value={editing.id} />
			<input type="hidden" name="category" value={editing.category} />
		{:else}
			<Label>{t('act.code')}<span class="text-destructive">*</span><Input name="code" required pattern="[A-Za-z][A-Za-z0-9_]{'{1,39}'}" placeholder="BANK_LETTER" class="font-mono uppercase" /></Label>
			<Label>{t('act.category')}<span class="text-destructive">*</span>
				<Select name="category" bind:value={category}>{#each CATEGORIES as c (c)}<option value={c}>{t(`act.cat.${c}`)}</option>{/each}</Select>
			</Label>
		{/if}
		<Label>{t('act.nameEn')}<span class="text-destructive">*</span><Input name="nameEn" required maxlength={100} value={b?.name.en ?? ''} /></Label>
		<Label>{t('act.nameAr')}<span class="text-destructive">*</span><Input name="nameAr" required maxlength={100} dir="rtl" value={b?.name.ar ?? ''} /></Label>
		<Label>{t('act.descriptionEn')}<Input name="descriptionEn" maxlength={500} value={b?.description?.en ?? ''} /></Label>
		<Label>{t('act.descriptionAr')}<Input name="descriptionAr" maxlength={500} dir="rtl" value={b?.description?.ar ?? ''} /></Label>
		<Label>{t('act.icon')}<Select name="icon" value={b?.icon ?? 'file'}>{#each COUNTRY_ACTIVITY_ICONS as i (i)}<option value={i}>{t(`act.icon.${i}`)}</option>{/each}</Select></Label>
		<Label>{t('act.colour')}<input type="color" name="colour" value={b?.colour ?? '#0ea5e9'} class="h-9 w-full rounded-md border bg-background p-1" /></Label>
		<fieldset class="grid gap-1 text-sm sm:col-span-2">
			<legend class="mb-1 font-medium">{t('act.appliesTo')}</legend>
			<div class="flex flex-wrap gap-4">
				{#each ['application', 'trip'] as s (s)}<label class="flex items-center gap-2"><input type="checkbox" name="appliesTo" value={s} checked={b ? b.appliesTo.includes(s) : s === 'application'} />{t(`act.scope.${s}`)}</label>{/each}
				<label class="flex items-center gap-2"><input type="checkbox" name="autoProcess" checked={b?.autoProcess ?? false} />{t('act.autoProcess')}</label>
			</div>
		</fieldset>

		{#if category === 'http'}
			<Label>{t('des.connection')}<span class="text-destructive">*</span>
				<Select name="connection" required value={b?.http?.connection ?? ''}>
					<option value=""></option>
					{#each data.connections as c (c.name)}<option value={c.name}>{c.name} ({c.host})</option>{/each}
				</Select>
			</Label>
			<div class="grid grid-cols-[6rem_minmax(0,1fr)] gap-2">
				<Label>{t('des.method')}<Select name="method" value={b?.http?.method ?? 'POST'}>{#each ['GET', 'POST', 'PUT'] as m (m)}<option value={m}>{m}</option>{/each}</Select></Label>
				<Label>{t('des.path')}<Input name="path" dir="ltr" class="font-mono" value={b?.http?.path ?? '/'} /></Label>
			</div>
			<p class="text-xs text-muted-foreground sm:col-span-2">{t('act.httpHelp')}</p>
		{:else if category === 'notification'}
			<Label class="sm:col-span-2">{t('act.message')}<span class="text-destructive">*</span><textarea name="message" required maxlength={500} rows="3" class={textareaClass}>{b?.notification?.message ?? ''}</textarea></Label>
		{:else}
			<Label class="sm:col-span-2">{t('act.question')}<span class="text-destructive">*</span><Input name="question" required maxlength={1000} value={b?.request?.question ?? ''} /></Label>
			<Label>{t('act.respondWithin')}<Input name="respondWithinDays" type="number" min="1" max="30" value={String(b?.request?.respondWithinDays ?? 14)} /></Label>
			{#if category === 'document'}
				<Label class="sm:col-span-2">{t('act.documents')}<span class="text-destructive">*</span>
					<textarea name="documents" required rows="4" class={textareaClass}>{(b?.request?.documents ?? []).map((d) => (d.required ? d.name : `${d.name}?`)).join('\n')}</textarea>
					<span class="text-xs font-normal text-muted-foreground">{t('act.documentsHelp')}</span>
				</Label>
			{:else}
				<Label>{t('act.form')}
					<Select name="formCode" value={b?.request?.formCode ?? ''}>
						<option value="">{t('des.none')}</option>
						{#each data.forms as fm (fm.code)}<option value={fm.code}>{fm.name[locale] ?? fm.code}</option>{/each}
					</Select>
				</Label>
			{/if}
		{/if}
		<div class="sm:col-span-2"><Button type="submit">{t('act.saveDraft')}</Button></div>
	</form>
</Dialog>

<Dialog open={!!noteFor} title={noteFor?.action === 'return' ? t('act.return') : t('act.submit')} description={noteFor?.action === 'return' ? t('act.returnHelp') : t('act.submitHelp')}>
	{#if noteFor}
		<form method="POST" action={`?/${noteFor.action}`} class="grid gap-3" onsubmit={() => (noteFor = null)}>
			<input type="hidden" name="id" value={noteFor.id} />
			<Label>{t('act.note')}<span class="text-destructive">*</span><Input name="note" required minlength={3} maxlength={1000} /></Label>
			<div class="flex gap-2"><Button type="submit">{noteFor.action === 'return' ? t('act.return') : t('act.submit')}</Button><Button type="button" variant="outline" onclick={() => (noteFor = null)}>{t('act.cancel')}</Button></div>
		</form>
	{/if}
</Dialog>
