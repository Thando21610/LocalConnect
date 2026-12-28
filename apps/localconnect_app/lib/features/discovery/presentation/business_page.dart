import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/models.dart';
import '../../../core/network/api_providers.dart';
import '../../../core/widgets/common.dart';
import '../../../core/widgets/form.dart';
import '../../auth/session.dart';
import '../../enquiries/providers.dart';
import '../../saved/saved_page.dart';

final businessProvider = FutureProvider.autoDispose.family<BusinessDetail, String>((ref, id) {
  refreshWhileVisible(ref, interval: const Duration(seconds: 30));
  return ref.watch(apiClientProvider).one('/businesses/$id', BusinessDetail.fromJson);
});

class BusinessPage extends ConsumerWidget {
  const BusinessPage({super.key, required this.id});

  final String id;

  Future<void> _enquire(BuildContext context, WidgetRef ref, Business business, {Item? item}) async {
    String? created;
    final sent = await showFormDialog(
      context,
      title: 'Enquire with ${business.name}',
      submitLabel: 'Send enquiry',
      success: 'Enquiry sent',
      fields: [
        FieldSpec('subject', 'Subject', initial: item == null ? '' : 'Enquiry about ${item.name}', required: true),
        const FieldSpec('message', 'Message', required: true, lines: 4),
      ],
      onSubmit: (v) async {
        final data = await ref.read(apiClientProvider).post('/enquiries', {
          'businessId': business.id,
          'itemId': item?.id,
          'subject': v['subject'],
          'message': v['message'],
        });
        created = EnquiryDetail.fromJson(data as Json).enquiry.id;
      },
    );
    if (sent && context.mounted) {
      ref.invalidate(inboxProvider);
      context.go('/enquiries/$created');
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final detail = ref.watch(businessProvider(id));
    final user = ref.watch(sessionProvider).user;
    final isCustomer = user?.role == Role.customer;
    final saved = isCustomer ? ref.watch(favouritesProvider).value?.any((b) => b.id == id) ?? false : false;

    return PageBody(
      children: [
        Align(
          alignment: Alignment.centerLeft,
          child: TextButton.icon(onPressed: () => context.go('/'), icon: const Icon(Icons.arrow_back), label: const Text('All businesses')),
        ),
        AsyncView(
          value: detail,
          onRetry: () => ref.invalidate(businessProvider(id)),
          data: (data) {
            final b = data.business;
            final contacts = [
              (Icons.place_outlined, [b.address, b.city].whereType<String>().join(', ')),
              if (b.phone != null) (Icons.call_outlined, b.phone!),
              if (b.email != null) (Icons.mail_outline, b.email!),
              if (b.website != null) (Icons.language, b.website!),
              if (b.openingHours != null) (Icons.schedule, b.openingHours!),
            ];
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                KiteCard(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(b.name, style: Theme.of(context).textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.w800)),
                      const SizedBox(height: 6),
                      Wrap(spacing: 8, children: [KiteBadge(b.category), const KiteBadge('Verified', tone: KiteTone.success)]),
                      const SizedBox(height: 12),
                      Text(b.description),
                      const SizedBox(height: 12),
                      for (final (icon, text) in contacts)
                        Padding(
                          padding: const EdgeInsets.symmetric(vertical: 2),
                          child: Row(children: [Icon(icon, size: 18), const SizedBox(width: 8), Expanded(child: SelectableText(text))]),
                        ),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    if (user == null)
                      FilledButton(
                        onPressed: () => context.go(Uri(path: '/signin', queryParameters: {'next': '/businesses/$id'}).toString()),
                        child: const Text('Sign in to send an enquiry'),
                      ),
                    if (isCustomer) ...[
                      FilledButton.icon(
                        onPressed: () => _enquire(context, ref, b),
                        icon: const Icon(Icons.chat_bubble_outline, size: 18),
                        label: const Text('Send enquiry'),
                      ),
                      BusyButton(
                        tonal: true,
                        icon: saved ? Icons.favorite : Icons.favorite_border,
                        label: saved ? 'Saved' : 'Save',
                        onPressed: () => attempt(context, () async {
                          final api = ref.read(apiClientProvider);
                          await (saved ? api.delete('/favourites/$id') : api.put('/favourites/$id'));
                          ref.invalidate(favouritesProvider);
                        }),
                      ),
                    ],
                    if (user != null)
                      TextButton.icon(
                        onPressed: () => showFormDialog(
                          context,
                          title: 'Report this listing',
                          submitLabel: 'Send report',
                          success: 'Thank you. An administrator will review it.',
                          fields: const [FieldSpec('reason', 'What is wrong?', required: true, lines: 3)],
                          onSubmit: (v) => ref.read(apiClientProvider).post('/businesses/$id/reports', v),
                        ),
                        icon: const Icon(Icons.flag_outlined, size: 18),
                        label: const Text('Report'),
                      ),
                  ],
                ),
                const SizedBox(height: 20),
                Text('Products and services', style: Theme.of(context).textTheme.titleLarge),
                if (data.items.isEmpty)
                  const EmptyState(icon: Icons.inventory_2_outlined, title: 'Nothing listed yet')
                else
                  for (final item in data.items)
                    Card(
                      child: ListTile(
                        title: Text(item.name),
                        subtitle: Text([
                          if (item.price != null) '${money(item.price!)}${item.unit == null ? '' : ' per ${item.unit}'}' else 'Price on request',
                          if (item.description != null) item.description!,
                        ].join('\n')),
                        trailing: isCustomer
                            ? TextButton(onPressed: () => _enquire(context, ref, b, item: item), child: const Text('Enquire'))
                            : null,
                      ),
                    ),
              ],
            );
          },
        ),
      ],
    );
  }
}
