import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_client.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import 'providers.dart';

class CataloguePage extends ConsumerWidget {
  const CataloguePage({super.key});

  Future<void> _edit(BuildContext context, WidgetRef ref, Item? item) => showFormDialog(
        context,
        title: item == null ? 'Add product or service' : 'Edit ${item.name}',
        submitLabel: 'Save item',
        success: 'Item saved',
        fields: [
          FieldSpec('type', 'Type', initial: item?.type ?? 'Service', required: true, choices: const {'Service': 'Service', 'Product': 'Product'}),
          FieldSpec('name', 'Name', initial: item?.name ?? '', required: true),
          FieldSpec('description', 'Description', initial: item?.description ?? '', lines: 3),
          FieldSpec('price', 'Price in rand (blank for on request)', initial: item?.price?.toStringAsFixed(2) ?? '', keyboard: TextInputType.number),
          FieldSpec('unit', 'Unit, e.g. hour or item', initial: item?.unit ?? ''),
          FieldSpec('isActive', 'Visibility', initial: '${item?.isActive ?? true}', required: true, choices: const {'true': 'Published', 'false': 'Paused'}),
        ],
        onSubmit: (v) async {
          final price = v['price']!.trim().replaceAll(',', '.');
          final parsed = double.tryParse(price);
          if (price.isNotEmpty && parsed == null) { throw const ApiException('Enter the price as a number.'); }
          final body = {...v, 'price': parsed, 'isActive': v['isActive'] == 'true'};
          final api = ref.read(apiClientProvider);
          await (item == null ? api.post('/business/items', body) : api.put('/business/items/${item.id}', body));
          ref.invalidate(itemsProvider);
        },
      );

  Future<void> _archive(BuildContext context, WidgetRef ref, Item item) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialog) => AlertDialog(
        title: Text('Archive ${item.name}?'),
        content: const Text('It will be removed from your listing.'),
        actions: [
          TextButton(onPressed: () => Navigator.of(dialog).pop(false), child: const Text('Cancel')),
          FilledButton(onPressed: () => Navigator.of(dialog).pop(true), child: const Text('Archive')),
        ],
      ),
    );
    if (confirmed != true || !context.mounted) {
      return;
    }
    await attempt(context, () async {
      await ref.read(apiClientProvider).delete('/business/items/${item.id}');
      ref.invalidate(itemsProvider);
    }, success: 'Item archived');
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return PageBody(
      title: 'Products and services',
      actions: [
        TextButton(onPressed: () => context.go('/biz'), child: const Text('Back to dashboard')),
        FilledButton.icon(onPressed: () => _edit(context, ref, null), icon: const Icon(Icons.add, size: 18), label: const Text('Add item')),
      ],
      children: [
        AsyncView(
          value: ref.watch(itemsProvider),
          onRetry: () => ref.invalidate(itemsProvider),
          data: (items) => items.isEmpty
              ? const EmptyState(icon: Icons.inventory_2_outlined, title: 'Nothing listed yet', message: 'Add what you sell so customers can find you.')
              : Column(
                  children: [
                    for (final item in items)
                      Card(
                        child: ListTile(
                          title: Text(item.name),
                          subtitle: Text('${item.type} · ${item.price == null ? 'Price on request' : money(item.price!)}${item.isActive ? '' : ' · Paused'}'),
                          onTap: () => _edit(context, ref, item),
                          trailing: IconButton(tooltip: 'Archive ${item.name}', onPressed: () => _archive(context, ref, item), icon: const Icon(Icons.archive_outlined)),
                        ),
                      ),
                  ],
                ),
        ),
      ],
    );
  }
}
