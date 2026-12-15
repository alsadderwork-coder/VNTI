<script lang="ts">
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { ShieldCheck, Plus, Users, ChevronDown, LockKeyhole } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { cn } from '@vnti/ui/utils';
	import type { RoleView } from '#lib/access.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');

	let selectedCode = $state<string | null>(null);
	let draft = $state<RoleView | null>(null);
	let fresh = $state(false);
	let open = $state<Record<string, boolean>>({});

	function pick(role: RoleView) {
		selectedCode = role.code;
		fresh = false;
		draft = structuredClone($state.snapshot(role)) as RoleView;
	}
	function create() {
		selectedCode = null;
		fresh = true;
		draft = { code: '', name: '', nameAr: '', description: '', permissions: [], builtIn: false, active: true, holders: 0 };
	}
	const has = (code: string) => draft?.permissions.includes(code) ?? false;
	function toggle(code: string, on: boolean) {
		if (!draft) return;
		draft.permissions = on ? [...new Set([...draft.permissions, code])] : draft.permissions.filter((p) => p !== code);
	}
	function toggleModule(codes: string[], on: boolean) {
		if (!draft) return;
		draft.permissions = on ? [...new Set([...draft.permissions, ...codes])] : draft.permissions.filter((p) => !codes.includes(p));
	}
	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form?.done) toast.success(form.done);
	});
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.roles')} subtitle={t('roles.description')} icon={ShieldCheck}>
		{#snippet actions()}<Button size="sm" onclick={create}><Plus class="size-4" />{t('roles.new')}</Button>{/snippet}
	</PageHeader>

	<div class="grid gap-4 lg:grid-cols-[20rem_minmax(0,1fr)]">
		<div class="grid content-start gap-2 stagger">
			{#each data.roles as role (role.code)}
				<button
					type="button"
					class={cn('grid gap-1 rounded-xl border bg-card p-3 text-start shadow-soft transition hover:-translate-y-0.5 hover:shadow-lift', selectedCode === role.code && 'ring-2 ring-primary/60')}
					onclick={() => pick(role)}>
					<div class="flex items-center gap-2">
						<span class="font-medium">{(ar ? role.nameAr : null) ?? role.name}</span>
						{#if role.builtIn}<Badge variant="secondary">{t('roles.builtIn')}</Badge>{/if}
						{#if !role.active}<Badge variant="outline">{t('roles.inactive')}</Badge>{/if}
					</div>
					<div class="flex items-center gap-3 text-xs text-muted-foreground">
						<code>{role.code}</code>
						<span class="inline-flex items-center gap-1"><Users class="size-3" />{role.holders}</span>
						<span>{t('roles.permissionCount', { count: role.permissions.length })}</span>
					</div>
				</button>
			{/each}
		</div>

		{#if draft}
			{#key selectedCode ?? 'new'}
				<Card class="p-5 animate-slide-in">
					<form method="POST" action="?/save" use:enhance={() => async ({ update }) => update({ reset: false })} class="grid gap-4">
						<div class="grid gap-3 sm:grid-cols-2">
							<label class="grid gap-1 text-xs font-medium">{t('roles.code')}
								<input name="code" class="h-9 rounded-md border bg-background px-2 font-mono text-sm" required pattern="[a-z][a-z0-9-]{'{'}1,39{'}'}" readonly={!fresh} bind:value={draft.code} />
							</label>
							<label class="flex items-end gap-2 pb-2 text-sm"><input type="checkbox" name="active" bind:checked={draft.active} />{t('roles.active')}</label>
							<label class="grid gap-1 text-xs font-medium">{t('roles.name')}<input name="name" class="h-9 rounded-md border bg-background px-2 text-sm" required bind:value={draft.name} /></label>
							<label class="grid gap-1 text-xs font-medium">{t('roles.nameAr')}<input name="nameAr" dir="rtl" class="h-9 rounded-md border bg-background px-2 text-sm" bind:value={draft.nameAr} /></label>
						</div>
						<label class="grid gap-1 text-xs font-medium">{t('des.description')}<textarea name="description" class="min-h-16 rounded-md border bg-background p-2 text-sm" bind:value={draft.description}></textarea></label>
						{#if draft.builtIn}<p class="flex items-center gap-1.5 text-xs text-muted-foreground"><LockKeyhole class="size-3.5" />{t('roles.builtInHelp')}</p>{/if}

						<div class="grid gap-2">
							{#each data.modules as m (m.code)}
								{@const codes = m.permissions.map((p) => p.code)}
								{@const count = codes.filter(has).length}
								<div class="overflow-hidden rounded-xl border">
									<div class="flex items-center gap-3 bg-muted/40 px-3 py-2">
										<button type="button" class="flex flex-1 items-center gap-2 text-start text-sm font-medium" onclick={() => (open[m.code] = !open[m.code])} aria-expanded={!!open[m.code]}>
											<ChevronDown class={cn('size-4 transition-transform', !open[m.code] && 'ltr:-rotate-90 rtl:rotate-90')} />{ar ? m.ar : m.en}
											<span class="text-xs font-normal text-muted-foreground">{count}/{codes.length}</span>
										</button>
										<label class="flex items-center gap-1.5 text-xs">
											<input type="checkbox" checked={count === codes.length} indeterminate={count > 0 && count < codes.length} onchange={(e) => toggleModule(codes, e.currentTarget.checked)} />{t('roles.all')}
										</label>
									</div>
									{#if open[m.code]}
										<div class="grid gap-1.5 p-3 sm:grid-cols-2 animate-fade">
											{#each m.permissions as p (p.code)}
												<label class="flex items-center gap-2 text-sm"><input type="checkbox" checked={has(p.code)} onchange={(e) => toggle(p.code, e.currentTarget.checked)} />{ar ? p.ar : p.en}<code class="ms-auto text-[10px] text-muted-foreground">{p.code}</code></label>
											{/each}
										</div>
									{/if}
								</div>
							{/each}
							{#each draft.permissions as p (p)}<input type="hidden" name="permission" value={p} />{/each}
						</div>
						<Button type="submit" class="justify-self-start">{t('prod.save')}</Button>
					</form>
				</Card>
			{/key}
		{:else}
			<div class="grid place-items-center rounded-xl border border-dashed p-10 text-sm text-muted-foreground">{t('roles.pick')}</div>
		{/if}
	</div>
</div>
