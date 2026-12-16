<script lang="ts">
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { Settings2, Plus, Copy, Send, CheckCheck, Undo2, Palette, Timer, ScanFace, Landmark } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { cn } from '@vnti/ui/utils';
	import { i18n } from '#lib/i18n.js';
	import type { SettingsVersion } from './+page.server.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));

	let selectedId = $state<string | null>(null);
	let fresh = $state(false);
	const active = $derived(data.versions.find((v) => v.status === 'Active'));
	const selected = $derived(data.versions.find((v) => v.id === selectedId) ?? (fresh ? null : active ?? data.versions[0] ?? null));
	const editable = $derived(fresh || selected?.status === 'Draft');
	// Live preview of the branding while it is edited.
	let b = $state({ title: '', titleAr: '', slogan: '', sloganAr: '', primary: '#2563eb', accent: '#0ea5e9', sidebar: '#0f172a', loginBackdrop: 'aurora', logo: '' });
	$effect(() => {
		const src = fresh ? null : selected?.body.branding;
		b = { title: src?.title ?? '', titleAr: src?.titleAr ?? '', slogan: src?.slogan ?? '', sloganAr: src?.sloganAr ?? '', primary: src?.primary ?? '#2563eb', accent: src?.accent ?? '#0ea5e9', sidebar: src?.sidebar ?? '#0f172a', loginBackdrop: src?.loginBackdrop ?? 'aurora', logo: src?.logo ?? '' };
	});
	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form?.done) {
			toast.success(form.done);
			if (form.selected) {
				selectedId = form.selected;
				fresh = false;
			}
		}
	});
	function readLogo(e: Event & { currentTarget: HTMLInputElement }) {
		const file = e.currentTarget.files?.[0];
		if (!file) return;
		if (file.size > 150 * 1024) {
			toast.error(t('set.logoTooBig'));
			return;
		}
		const reader = new FileReader();
		reader.onload = () => (b.logo = String(reader.result));
		reader.readAsDataURL(file);
	}
	const variant = (s: SettingsVersion['status']) => (s === 'Active' ? 'success' : s === 'Draft' || s === 'AwaitingActivation' ? 'warning' : 'secondary');
	const field = 'h-9 rounded-md border bg-background px-2 text-sm disabled:opacity-70';
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.settings')} subtitle={t('set.description')} icon={Settings2}>
		{#snippet actions()}<Button size="sm" onclick={() => ((fresh = true), (selectedId = null))}><Plus class="size-4" />{t('set.new')}</Button>{/snippet}
	</PageHeader>

	<div class="grid gap-4 lg:grid-cols-[17rem_minmax(0,1fr)]">
		<div class="grid content-start gap-2 stagger">
			{#each data.versions as v (v.id)}
				<button type="button" class={cn('grid gap-1 rounded-xl border bg-card p-3 text-start shadow-soft transition hover:shadow-lift', selected?.id === v.id && !fresh && 'ring-2 ring-primary/60')} onclick={() => ((selectedId = v.id), (fresh = false))}>
					<div class="flex items-center gap-2"><span class="font-medium">v{v.versionNumber} {v.name}</span><Badge variant={variant(v.status)}>{status(v.status)}</Badge></div>
					<span class="text-xs text-muted-foreground">{f.dateTime(v.activatedAt ?? v.createdAt)}</span>
				</button>
			{:else}
				<p class="text-sm text-muted-foreground">{t('set.none')}</p>
			{/each}
		</div>

		<div class="grid content-start gap-4">
			{#if selected || fresh}
				<form method="POST" action="?/save" use:enhance={() => async ({ update }) => update({ reset: false })} class="grid gap-4">
					<input type="hidden" name="id" value={fresh ? '' : selected?.id} />
					<Card class="gap-3 p-5">
						<div class="flex flex-wrap items-center gap-3">
							<input name="name" required maxlength="100" class="{field} flex-1 text-base font-semibold" placeholder={t('set.name')} value={fresh ? '' : selected?.name} disabled={!editable} />
							{#if selected && !fresh}<Badge variant={variant(selected.status)}>{status(selected.status)}</Badge>{/if}
						</div>
						<input name="description" maxlength="500" class={field} placeholder={t('des.description')} value={fresh ? '' : (selected?.description ?? '')} disabled={!editable} />
						{#if selected?.status === 'Active'}<Alert>{t('set.activeHelp', { who: selected.activatedBy ?? '', when: f.dateTime(selected.activatedAt) })}</Alert>{/if}
					</Card>

					<Card class="gap-4 p-5">
						<h2 class="flex items-center gap-2 font-semibold"><Palette class="size-4" />{t('set.branding')}</h2>
						<div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_18rem]">
							<div class="grid gap-3 sm:grid-cols-2">
								<label class="grid gap-1 text-xs font-medium">{t('set.title')}<input name="title" maxlength="60" class={field} bind:value={b.title} disabled={!editable} /></label>
								<label class="grid gap-1 text-xs font-medium">{t('set.titleAr')}<input name="titleAr" dir="rtl" maxlength="60" class={field} bind:value={b.titleAr} disabled={!editable} /></label>
								<label class="grid gap-1 text-xs font-medium">{t('set.slogan')}<input name="slogan" maxlength="140" class={field} bind:value={b.slogan} disabled={!editable} /></label>
								<label class="grid gap-1 text-xs font-medium">{t('set.sloganAr')}<input name="sloganAr" dir="rtl" maxlength="140" class={field} bind:value={b.sloganAr} disabled={!editable} /></label>
								{#each [['primary', 'set.primary'], ['accent', 'set.accent'], ['sidebar', 'set.sidebar']] as [key, label] (key)}
									<label class="grid gap-1 text-xs font-medium">{t(label)}
										<span class="flex items-center gap-2"><input type="color" class="h-9 w-12 rounded border" bind:value={b[key as 'primary']} disabled={!editable} /><input name={key} class="{field} flex-1 font-mono" bind:value={b[key as 'primary']} disabled={!editable} /></span>
									</label>
								{/each}
								<label class="grid gap-1 text-xs font-medium">{t('set.backdrop')}
									<select name="loginBackdrop" class={field} bind:value={b.loginBackdrop} disabled={!editable}>
										{#each ['aurora', 'globe', 'plain'] as k (k)}<option value={k}>{t(`set.backdrop.${k}`)}</option>{/each}
									</select>
								</label>
								<label class="grid gap-1 text-xs font-medium">{t('set.logo')}
									<input type="file" accept="image/png,image/webp,image/svg+xml" class="text-xs" onchange={readLogo} disabled={!editable} />
									<input type="hidden" name="logo" value={b.logo} />
								</label>
							</div>
							<!-- Preview of the sign-in header with these colours. -->
							<div class="overflow-hidden rounded-xl border shadow-soft">
								<div class="flex items-center gap-2 px-3 py-2 text-white" style:background={b.sidebar}>
									{#if b.logo}<img src={b.logo} alt="" class="size-7 rounded object-contain" />{:else}<span class="flex size-7 items-center justify-center rounded text-xs font-bold" style:background={b.primary}>V</span>{/if}
									<span class="text-sm font-semibold">{(page.data.locale === 'ar' ? b.titleAr : b.title) || 'VNTI'}</span>
								</div>
								<div class="grid gap-2 p-4" style:background={`linear-gradient(135deg, ${b.primary}22, ${b.accent}22)`}>
									<p class="text-xs text-muted-foreground">{(page.data.locale === 'ar' ? b.sloganAr : b.slogan) || t('set.previewSlogan')}</p>
									<span class="justify-self-start rounded-md px-3 py-1.5 text-xs font-medium text-white" style:background={b.primary}>{t('set.previewButton')}</span>
									<span class="h-1.5 w-24 rounded-full" style:background={b.accent}></span>
								</div>
							</div>
						</div>
					</Card>

					<div class="grid gap-4 md:grid-cols-2">
						<Card class="gap-3 p-5">
							<h2 class="flex items-center gap-2 font-semibold"><Timer class="size-4" />{t('set.caseHandling')}</h2>
							<label class="grid gap-1 text-xs font-medium">{t('set.dueHours')}<input name="defaultDueHours" type="number" min="1" max="8760" class={field} value={fresh ? '' : (selected?.body.caseHandling?.defaultDueHours ?? '')} disabled={!editable} /></label>
							<label class="grid gap-1 text-xs font-medium">{t('set.rfiDays')}<input name="rfiDefaultDays" type="number" min="1" max="30" class={field} value={fresh ? 14 : (selected?.body.caseHandling?.rfiDefaultDays ?? 14)} disabled={!editable} /></label>
						</Card>
						<Card class="gap-3 p-5">
							<h2 class="flex items-center gap-2 font-semibold"><ScanFace class="size-4" />{t('set.evidence')}</h2>
							<label class="grid gap-1 text-xs font-medium">{t('set.minFace')}<input name="minFaceMatchConfidence" type="number" min="0" max="1" step="0.01" class={field} value={fresh ? '' : (selected?.body.evidence?.minFaceMatchConfidence ?? '')} disabled={!editable} />
								<span class="font-normal text-muted-foreground">{t('set.minFaceHelp')}</span>
							</label>
						</Card>
					</div>
					{#if editable}<Button type="submit" class="justify-self-start">{t('prod.save')}</Button>{/if}
				</form>

				{#if selected && !fresh}
					<div class="flex flex-wrap gap-2">
						{#if selected.status === 'Draft'}
							<form method="POST" action="?/submit" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit" variant="outline"><Send class="size-4" />{t('set.submit')}</Button></form>
						{:else if selected.status === 'AwaitingActivation'}
							{#if selected.submittedBy === data.me}<span class="self-center text-sm text-muted-foreground">{t('set.waiting')}</span>{:else}
								<form method="POST" action="?/activate" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit"><CheckCheck class="size-4" />{t('set.activate')}</Button></form>
								<form method="POST" action="?/return" use:enhance class="flex gap-2"><input type="hidden" name="id" value={selected.id} /><input name="reason" required class={field} placeholder={t('common.reason')} /><Button type="submit" variant="outline"><Undo2 class="size-4" />{t('prod.return')}</Button></form>
							{/if}
						{/if}
						<form method="POST" action="?/duplicate" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit" variant="ghost"><Copy class="size-4" />{t('set.duplicate')}</Button></form>
					</div>
				{/if}
			{:else}
				<div class="grid place-items-center rounded-xl border border-dashed p-10 text-sm text-muted-foreground">{t('set.none')}</div>
			{/if}

			<Card class="gap-2 p-5">
				<h2 class="flex items-center gap-2 font-semibold"><Landmark class="size-4" />{t('set.governance')}</h2>
				<p class="text-sm text-muted-foreground">{t('set.governanceHelp')}</p>
				{#if data.retention}
					<dl class="grid grid-cols-[minmax(0,14rem)_1fr] gap-x-3 gap-y-1 text-xs">
						{#each Object.entries(data.retention) as [k, v] (k)}<dt class="text-muted-foreground">{k}</dt><dd class="font-mono">{typeof v === 'object' ? JSON.stringify(v) : String(v)}</dd>{/each}
					</dl>
				{/if}
			</Card>
		</div>
	</div>
</div>
