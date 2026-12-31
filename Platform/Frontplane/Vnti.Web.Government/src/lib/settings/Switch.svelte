<!-- A yes or no setting with its explanation. -->
<script lang="ts">
	let { name, checked = $bindable(false), disabled, label, help }: { name: string; checked?: boolean; disabled?: boolean; label: string; help?: string } = $props();
</script>

<label class="flex items-start gap-2 text-sm"><input type="checkbox" {name} class="mt-1" bind:checked {disabled} /><span><span class="font-medium">{label}</span>{#if help}<span class="block text-muted-foreground">{help}</span>{/if}</span></label>
