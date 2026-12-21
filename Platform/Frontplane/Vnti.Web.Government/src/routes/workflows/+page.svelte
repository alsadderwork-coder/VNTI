<script lang="ts">
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Workflow, Boxes, History, ArrowRight, GitBranch, Copy, Download, Upload, Archive, ArchiveRestore, Tags, Power, PowerOff, FilePlus2, Trash2, Plus } from '@lucide/svelte';
	import { page } from '$app/state';
	import NewServiceDialog from '#lib/products/NewServiceDialog.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { WorkflowLibraryEntry } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	let creating = $state(false);
	$effect(() => {
		if (form && 'creating' in form && form.creating) creating = true;
	});

	type Mode = 'clone' | 'deactivate' | 'classify' | 'import' | null;
	let mode = $state<Mode>(null);
	let target = $state<WorkflowLibraryEntry | null>(null);
	let open = $state(false);
	let selected = $state<string[]>([]);
	const show = (m: Mode, entry: WorkflowLibraryEntry | null = null) => {
		mode = m;
		target = entry;
		open = true;
	};

	const versionsOf = (code: string) => data.products.filter((p) => p.productCode === code).sort((a, b) => b.versionNumber - a.versionNumber);
	const steps = (json: string) => {
		try {
			return (JSON.parse(json).workflow?.steps ?? []).length as number;
		} catch {
			return 0;
		}
	};
	const variant = (s: string) => (s === 'Published' ? 'success' : s === 'Draft' || s === 'AwaitingApproval' ? 'warning' : 'secondary');
	const itemVariant = (s: string) => (s === 'New' ? 'info' : s === 'Identical' ? 'secondary' : s === 'Conflict' ? 'warning' : 'destructive');
	const filterHref = (cls: string, archived: boolean) => {
		const q = new URLSearchParams();
		if (cls) q.set('class', cls);
		if (archived) q.set('archived', '1');
		const s = q.toString();
		return s ? `?${s}` : '?';
	};
	const exportHref = $derived(`/workflows/export?${selected.map((id) => `product=${encodeURIComponent(id)}`).join('&')}`);
	const toggle = (id: string) => (selected = selected.includes(id) ? selected.filter((s) => s !== id) : [...selected, id]);
	const dialogTitle = $derived(
		mode === 'clone' ? t('wfl.clone') : mode === 'deactivate' ? t('wfl.deactivate') : mode === 'classify' ? t('wfl.classify') : t('wfl.import')
	);
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.workflows')} subtitle={t('wfl.description')} icon={Workflow}>
		{#snippet actions()}
			<Button size="sm" onclick={() => (creating = true)}><Plus class="size-4" />{t('svcNew.title')}</Button>
			<a class={buttonClass('outline', 'sm')} href="/workflows/blocks"><Boxes class="size-4" />{t('nav.blocks')}</a>
			<a class={buttonClass('outline', 'sm')} href="/workflows/runs"><History class="size-4" />{t('nav.runs')}</a>
			<Button size="sm" variant="outline" onclick={() => show('import')}><Upload class="size-4" />{t('wfl.import')}</Button>
			{#if selected.length}
				<a class={buttonClass('default', 'sm')} href={exportHref} data-sveltekit-reload><Download class="size-4" />{t('wfl.export', { count: selected.length })}</a>
			{/if}
		{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if data.legalBlocks.length}
		<Alert variant="destructive" title={t('prod.legal.blocked')}>
			<ul class="list-disc ps-5">{#each data.legalBlocks as p (p)}<li>{p}</li>{/each}</ul>
			<a href="/settings" class="text-sm underline">{t('nav.settings')}</a>
		</Alert>
	{/if}
	{#if form && 'done' in form && form.done}<Alert>{t(`wfl.done.${form.done}`)}</Alert>{/if}

	{#if form && 'imported' in form && form.imported}
		<Card class="grid gap-2 p-5">
			<p class="font-semibold">{t('wfl.imported')}</p>
			<ul class="grid gap-1 text-sm">
				{#each form.imported as item (item.kind + item.sourceCode)}
					<li class="flex flex-wrap items-center gap-2">
						<Badge variant={item.draftId ? 'success' : 'secondary'}>{t(`wfl.result.${item.result}`)}</Badge>
						<code class="rounded bg-muted px-1.5 text-xs">{item.code}</code>
						{#if item.draftId && item.kind === 'product'}<a class="text-primary underline-offset-4 hover:underline" href={`/workflows/${item.draftId}`}>v{item.versionNumber}</a>{/if}
						{#if item.draftId && item.kind === 'block'}<a class="text-primary underline-offset-4 hover:underline" href={`/workflows/blocks/${item.draftId}`}>v{item.versionNumber}</a>{/if}
						{#if item.draftId && item.kind === 'activity'}<a class="text-primary underline-offset-4 hover:underline" href="/workflows/activities">v{item.versionNumber}</a>{/if}
					</li>
				{/each}
			</ul>
		</Card>
	{/if}

	{#if form && 'preview' in form && form.preview}
		<Card class="grid gap-4 p-5">
			<div>
				<p class="font-semibold">{t('wfl.previewTitle')}</p>
				<p class="text-sm text-muted-foreground">{t('wfl.previewHelp', { source: form.preview.source, date: f.dateTime(form.preview.exportedAt) })}</p>
			</div>
			<form method="POST" action="?/import" class="grid gap-3">
				<input type="hidden" name="packageText" value={form.packageText} />
				<Table columns={[t('wfl.kind'), t('blk.code'), t('wfl.state'), { label: t('wfl.action'), actions: true }]}>
							{#each form.preview.items as item (item.kind + item.code)}
								{@const key = `${item.kind}|${item.code}`}
								<tr>
									<td>{t(`wfl.kind.${item.kind}`)}</td>
									<td><code class="rounded bg-muted px-1.5 text-xs">{item.code}</code> <span class="text-xs text-muted-foreground">v{item.sourceVersion} · {item.name}</span></td>
									<td>
										<Badge variant={itemVariant(item.status)}>{t(`wfl.item.${item.status}`)}</Badge>
										{#each item.details as detail, i (i)}<p class="mt-1 text-xs text-muted-foreground">{detail}</p>{/each}
									</td>
									<td class="actions"><div class="grid gap-2">
										<input type="hidden" name="item" value={key} />
										<Select name={`action:${key}`} value={item.defaultResolution} disabled={item.status === 'MissingDependency'}>
											<option value="skip">{t('wfl.result.skip')}</option>
											<option value="import">{item.status === 'New' ? t('wfl.result.import') : t('wfl.result.newVersion')}</option>
											<option value="rename">{t('wfl.result.rename')}</option>
										</Select>
										<Input name={`newCode:${key}`} placeholder={t('wfl.newCode')} aria-label={t('wfl.newCode')} />
									</div></td>
								</tr>
							{/each}
				</Table>
				<p class="text-xs text-muted-foreground">{t('wfl.importNote')}</p>
				<div class="flex justify-end"><Button type="submit"><Upload class="size-4" />{t('wfl.importDrafts')}</Button></div>
			</form>
		</Card>
	{/if}

	<div class="flex flex-wrap items-center gap-2 text-sm">
		<Tags class="size-4 text-muted-foreground" />
		<a class={buttonClass(data.classification ? 'ghost' : 'secondary', 'sm')} href={filterHref('', data.archived)}>{t('wfl.all')}</a>
		{#each data.classifications as cls (cls)}
			<a class={buttonClass(data.classification === cls ? 'secondary' : 'ghost', 'sm')} href={filterHref(cls, data.archived)}>{cls}</a>
		{/each}
		<a class="{buttonClass('ghost', 'sm')} ms-auto" href={filterHref(data.classification, !data.archived)}>
			{data.archived ? t('wfl.hideArchived') : t('wfl.showArchived')}
		</a>
	</div>

	{#if !data.library.length}
		<EmptyState icon={Workflow} title={t('wfl.empty')} />
	{/if}
	<div class="grid gap-4 stagger lg:grid-cols-2">
		{#each data.library as entry (entry.code)}
			{@const versions = versionsOf(entry.code)}
			{@const latest = versions[0]}
			<Card class="grid content-start gap-4 p-4 sm:p-5 {entry.archived ? 'opacity-70' : ''}">
				<div class="flex items-start gap-3">
					<span class="flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><GitBranch class="size-5" /></span>
					<div class="min-w-0 flex-1">
						<div class="flex flex-wrap items-center gap-2">
							<span class="font-semibold">{entry.name}</span>
							<code class="rounded bg-muted px-1.5 text-xs">{entry.code}</code>
							{#if entry.archived}<Badge variant="secondary">{t('wfl.archived')}</Badge>
							{:else if entry.active}<Badge variant="success">{t('wfl.offered')}</Badge>
							{:else}<Badge variant="warning">{t('wfl.notOffered')}</Badge>{/if}
						</div>
						<p class="text-xs text-muted-foreground">{t('wfl.versions', { count: versions.length })}</p>
						{#if entry.classifications.length}
							<div class="mt-1 flex flex-wrap gap-1">{#each entry.classifications as cls (cls)}<Badge variant="outline">{cls}</Badge>{/each}</div>
						{/if}
					</div>
				</div>
				<ol class="grid gap-1.5">
					{#each versions.slice(0, 4) as v (v.id)}
						<li class="flex flex-wrap items-center gap-2 rounded-lg border px-3 py-2 text-sm">
							<input type="checkbox" class="size-4 accent-primary" checked={selected.includes(v.id)} onchange={() => toggle(v.id)} aria-label={t('wfl.select')} />
							<span class="font-mono text-xs text-muted-foreground">v{v.versionNumber}</span>
							<Badge variant={variant(v.status)}>{status(v.status)}</Badge>
							<span class="order-last w-full text-xs break-words text-muted-foreground sm:order-none sm:w-auto sm:min-w-0 sm:flex-1 sm:truncate">{v.changeNote ?? f.dateTime(v.publishedAt ?? v.createdAt)}</span>
							<span class="ms-auto text-xs text-muted-foreground">{t('wfl.steps', { count: steps(v.designJson ?? v.definitionJson) })}</span>
							{#if v.status === 'Draft'}
								<form method="POST" action="?/remove" onsubmit={(e) => { if (!confirm(t('common.deleteDraftConfirm'))) e.preventDefault(); }}><input type="hidden" name="id" value={v.id} /><Button size="sm" variant="ghost" type="submit" class="text-destructive" aria-label={t('common.deleteDraft')} title={t('common.deleteDraft')}><Trash2 class="size-4" /></Button></form>
							{/if}
							<a class={buttonClass('ghost', 'sm')} href={`/workflows/${v.id}`} aria-label={t('wfl.open')}><ArrowRight class="size-4 rtl:rotate-180" /></a>
						</li>
					{/each}
				</ol>
				<div class="flex flex-wrap gap-2 sm:justify-end">
					{#if !entry.archived && latest}
						<form method="POST" action="?/newVersion"><input type="hidden" name="id" value={latest.id} /><Button size="sm" type="submit">{t('prod.newVersion')}</Button></form>
						<form method="POST" action="?/blank"><input type="hidden" name="id" value={latest.id} /><Button size="sm" variant="outline" type="submit" title={t('wfl.newBlankHelp')}><FilePlus2 class="size-4" />{t('wfl.newBlank')}</Button></form>
						<Button size="sm" variant="outline" onclick={() => show('clone', entry)}><Copy class="size-4" />{t('wfl.clone')}</Button>
						<Button size="sm" variant="outline" onclick={() => show('classify', entry)}><Tags class="size-4" />{t('wfl.classify')}</Button>
						{#if entry.active}
							<Button size="sm" variant="outline" onclick={() => show('deactivate', entry)}><PowerOff class="size-4" />{t('wfl.deactivate')}</Button>
						{:else}
							<form method="POST" action="?/activate"><input type="hidden" name="code" value={entry.code} /><Button size="sm" variant="outline" type="submit"><Power class="size-4" />{t('wfl.activate')}</Button></form>
							<form method="POST" action="?/archive"><input type="hidden" name="code" value={entry.code} /><Button size="sm" variant="ghost" type="submit"><Archive class="size-4" />{t('wfl.archive')}</Button></form>
						{/if}
					{:else if entry.archived}
						<form method="POST" action="?/archive"><input type="hidden" name="code" value={entry.code} /><input type="hidden" name="restore" value="1" /><Button size="sm" variant="outline" type="submit"><ArchiveRestore class="size-4" />{t('wfl.restore')}</Button></form>
					{/if}
				</div>
			</Card>
		{/each}
	</div>
</div>

<Dialog bind:open title={dialogTitle}>
	{#if mode === 'clone' && target}
		{@const source = versionsOf(target.code)[0]}
		<form method="POST" action="?/clone" class="grid gap-3">
			<input type="hidden" name="id" value={source?.id} />
			<p class="text-sm text-muted-foreground">{t('wfl.cloneHelp', { code: target.code, version: source?.versionNumber ?? 0 })}</p>
			<Label>{t('blk.code')}<Input name="code" required maxlength={40} pattern="[A-Za-z0-9-]+" /></Label>
			<Label>{t('case.name')}<Input name="name" value={target.name} /></Label>
			<Button type="submit"><Copy class="size-4" />{t('wfl.clone')}</Button>
		</form>
	{:else if mode === 'deactivate' && target}
		<form method="POST" action="?/deactivate" class="grid gap-3">
			<input type="hidden" name="code" value={target.code} />
			<p class="text-sm text-muted-foreground">{t('wfl.deactivateHelp')}</p>
			<Label>{t('wfl.reason')}<Textarea name="reason" required minlength={3} rows={3} /></Label>
			<Button type="submit" variant="destructive"><PowerOff class="size-4" />{t('wfl.deactivate')}</Button>
		</form>
	{:else if mode === 'classify' && target}
		<form method="POST" action="?/classify" class="grid gap-3">
			<input type="hidden" name="code" value={target.code} />
			<Label>{t('wfl.classifications')}<Input name="classifications" value={target.classifications.join(', ')} placeholder="visitor, business" /></Label>
			<p class="text-xs text-muted-foreground">{t('wfl.classifyHelp')}</p>
			<Button type="submit"><Tags class="size-4" />{t('common.save')}</Button>
		</form>
	{:else if mode === 'import'}
		<form method="POST" action="?/preview" enctype="multipart/form-data" class="grid gap-3">
			<p class="text-sm text-muted-foreground">{t('wfl.importHelp')}</p>
			<Input type="file" name="package" accept="application/json,.json" required />
			<Button type="submit"><Upload class="size-4" />{t('wfl.previewAction')}</Button>
		</form>
	{/if}
</Dialog>

<NewServiceDialog bind:open={creating} products={data.products} {t} />
