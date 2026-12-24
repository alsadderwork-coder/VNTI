<script lang="ts">
	import { inputClass } from '@vnti/ui/input.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { ShieldCheck, Plus, Users, LockKeyhole } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { cn } from '@vnti/ui/utils';
	import PermissionPicker from '#lib/PermissionPicker.svelte';
	import type { RoleView } from '#lib/access.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');

	let selectedCode = $state<string | null>(null);
	let draft = $state<RoleView | null>(null);
	let fresh = $state(false);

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
	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form?.done) toast.success(form.done);
	});
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.roles')} subtitle={t('roles.description')} icon={ShieldCheck}>
		{#snippet actions()}<Button size="sm" onclick={create}><Plus class="size-4" />{t('roles.new')}</Button>{/snippet}
	</PageHeader>

	<div class="grid gap-4 lg:grid-cols-[20rem_minmax(0,1fr)]">
		<div class="grid content-start gap-2 stagger">
			{#each data.roles as role (role.code)}
				<button
					type="button"
					class={cn('grid gap-1 rounded-xl border bg-card p-3 text-start shadow-soft transition-colors hover:border-primary/50', selectedCode === role.code && 'border-primary bg-primary/5')}
					onclick={() => pick(role)}>
					<div class="flex flex-wrap items-center gap-2">
						<span class="font-medium">{(ar ? role.nameAr : null) ?? role.name}</span>
						{#if role.builtIn}<Badge variant="secondary">{t('roles.builtIn')}</Badge>{/if}
						{#if !role.active}<Badge variant="outline">{t('roles.inactive')}</Badge>{/if}
					</div>
					<div class="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
						<code>{role.code}</code>
						<span class="inline-flex items-center gap-1"><Users class="size-3" />{role.holders}</span>
						<span>{t('roles.permissionCount', { count: role.permissions.length })}</span>
					</div>
				</button>
			{/each}
		</div>

		{#if draft}
			{#key selectedCode ?? 'new'}
				<Card class="p-4 sm:p-4">
					<form method="POST" action="?/save" use:enhance={() => async ({ update }) => update({ reset: false })} class="grid gap-4">
						<div class="grid gap-4 sm:grid-cols-2">
							<Label>{t('roles.code')}
								<input name="code" class={cn(inputClass, 'font-mono')} required pattern="[a-z][a-z0-9\-]{'{'}1,39{'}'}" readonly={!fresh} bind:value={draft.code} />
							</Label>
							<label class="flex items-end gap-2 pb-2 text-sm"><input type="checkbox" name="active" bind:checked={draft.active} />{t('roles.active')}</label>
							<Label>{t('roles.name')}<input name="name" class={inputClass} required bind:value={draft.name} /></Label>
							<Label>{t('roles.nameAr')}<input name="nameAr" dir="rtl" class={inputClass} bind:value={draft.nameAr} /></Label>
						</div>
						<Label>{t('des.description')}<textarea name="description" class={textareaClass} bind:value={draft.description}></textarea></Label>
						{#if draft.builtIn}<p class="flex items-center gap-1.5 text-xs text-muted-foreground"><LockKeyhole class="size-3.5" />{t('roles.builtInHelp')}</p>{/if}

						<PermissionPicker modules={data.modules} bind:selected={draft.permissions} />
						<Button type="submit" class="justify-self-start">{t('common.save')}</Button>
					</form>
				</Card>
			{/key}
		{:else}
			<div class="grid place-items-center rounded-xl border border-dashed p-6 text-sm text-muted-foreground">{t('roles.pick')}</div>
		{/if}
	</div>
</div>
