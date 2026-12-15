<script lang="ts">
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { ArrowLeft, KeyRound, ShieldCheck, ShieldX, Plus } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');
	const label = (code: string) => {
		for (const m of data.modules) {
			const p = m.permissions.find((x) => x.code === code);
			if (p) return ar ? p.ar : p.en;
		}
		return code;
	};
	const effective = $derived(new Set(data.access.effective));
	const fromRole = $derived(new Set(data.access.rolePermissions));
	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form?.done) toast.success(form.done);
	});
</script>

<div class="grid gap-6">
	<div class="flex items-center gap-2">
		<a class={buttonClass('ghost', 'sm')} href="/users" aria-label={t('common.back')}><ArrowLeft class="size-4 rtl:rotate-180" /></a>
		<PageHeader class="flex-1" title={data.user.displayName} subtitle={`${data.user.email} · ${data.access.role}`} icon={KeyRound} />
	</div>
	<Alert>{t('acc.lead')}</Alert>

	<div class="grid gap-4 lg:grid-cols-[minmax(0,1.2fr)_minmax(0,1fr)]">
		<Card class="p-5">
			<h2 class="font-semibold">{t('acc.effective')}</h2>
			<div class="grid gap-3">
				{#each data.modules as m (m.code)}
					<div>
						<div class="mb-1 text-xs font-medium text-muted-foreground">{ar ? m.ar : m.en}</div>
						<div class="flex flex-wrap gap-1.5">
							{#each m.permissions as p (p.code)}
								{@const on = effective.has(p.code)}
								{@const changed = on !== fromRole.has(p.code)}
								<span class="inline-flex items-center gap-1 rounded-full border px-2 py-0.5 text-xs {on ? 'border-emerald-500/40 bg-emerald-500/10' : 'text-muted-foreground line-through opacity-60'} {changed ? 'ring-2 ring-amber-400/60' : ''}">
									{#if on}<ShieldCheck class="size-3" />{:else}<ShieldX class="size-3" />{/if}{ar ? p.ar : p.en}
								</span>
							{/each}
						</div>
					</div>
				{/each}
				<p class="text-xs text-muted-foreground">{t('acc.ringHelp')}</p>
			</div>
		</Card>

		<Card class="p-5">
			<h2 class="font-semibold">{t('acc.add')}</h2>
			{#if data.self}
				<p class="text-sm text-muted-foreground">{t('acc.self')}</p>
			{:else}
				<form method="POST" action="?/add" use:enhance class="grid gap-3">
					<label class="grid gap-1 text-xs font-medium">{t('acc.permission')}
						<select name="permission" class="h-9 rounded-md border bg-background px-2 text-sm" required>
							{#each data.modules as m (m.code)}<optgroup label={ar ? m.ar : m.en}>{#each m.permissions as p (p.code)}<option value={p.code}>{ar ? p.ar : p.en}</option>{/each}</optgroup>{/each}
						</select>
					</label>
					<div class="flex gap-4 text-sm">
						<label class="flex items-center gap-2"><input type="radio" name="grant" value="true" checked />{t('acc.grant')}</label>
						<label class="flex items-center gap-2"><input type="radio" name="grant" value="false" />{t('acc.deny')}</label>
					</div>
					<div class="grid gap-3 sm:grid-cols-2">
						<label class="grid gap-1 text-xs font-medium">{t('acc.starts')}<input type="datetime-local" name="startsAt" class="h-9 rounded-md border bg-background px-2 text-sm" /></label>
						<label class="grid gap-1 text-xs font-medium">{t('acc.ends')}<input type="datetime-local" name="endsAt" class="h-9 rounded-md border bg-background px-2 text-sm" /></label>
					</div>
					<label class="grid gap-1 text-xs font-medium">{t('common.reason')}<textarea name="reason" required minlength="3" maxlength="500" class="min-h-20 rounded-md border bg-background p-2 text-sm"></textarea></label>
					<Button type="submit"><Plus class="size-4" />{t('acc.addButton')}</Button>
				</form>
			{/if}
		</Card>
	</div>

	<Card class="p-5">
		<h2 class="font-semibold">{t('acc.exceptions')}</h2>
		{#if !data.access.overrides.length}<p class="text-sm text-muted-foreground">{t('acc.none')}</p>{/if}
		<div class="grid gap-2 stagger">
			{#each data.access.overrides as o (o.id)}
				<div class="flex flex-wrap items-center gap-2 rounded-lg border px-3 py-2 text-sm">
					<Badge variant={o.grant ? 'success' : 'destructive'}>{o.grant ? t('acc.grant') : t('acc.deny')}</Badge>
					<span class="font-medium">{label(o.permission)}</span>
					<span class="text-xs text-muted-foreground">{f.dateTime(o.startsAt)} → {o.endsAt ? f.dateTime(o.endsAt) : t('acc.noEnd')}</span>
					{#if o.revokedAt}<Badge variant="secondary">{t('acc.revoked')}</Badge>{:else if o.activeNow}<Badge variant="success">{t('acc.activeNow')}</Badge>{:else}<Badge variant="outline">{t('acc.notActive')}</Badge>{/if}
					<span class="w-full text-xs text-muted-foreground">{o.reason} · {o.createdBy}</span>
					{#if !o.revokedAt}
						<form method="POST" action="?/revoke" use:enhance class="ms-auto"><input type="hidden" name="exception" value={o.id} /><Button size="sm" variant="ghost" type="submit">{t('acc.revoke')}</Button></form>
					{/if}
				</div>
			{/each}
		</div>
	</Card>
</div>
