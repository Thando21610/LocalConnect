import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/widgets/common.dart';
import '../auth/session.dart';
import 'providers.dart';

class InboxPage extends ConsumerWidget {
  const InboxPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final isBusiness = ref.watch(sessionProvider).user?.role == Role.businessOwner;
    final filter = ref.watch(inboxFilterProvider);
    return PageBody(
      title: isBusiness ? 'Customer enquiries' : 'Your enquiries',
      actions: [
        IconButton(tooltip: 'Refresh', onPressed: () => ref.invalidate(inboxProvider), icon: const Icon(Icons.refresh)),
      ],
      children: [
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            for (final (status, label) in const [(null, 'All'), ('New', 'New'), ('InProgress', 'In progress'), ('Quoted', 'Quoted'), ('Closed', 'Closed')])
              ChoiceChip(
                label: Text(label),
                selected: filter == status,
                onSelected: (_) => ref.read(inboxFilterProvider.notifier).select(status),
              ),
          ],
        ),
        const SizedBox(height: 8),
        AsyncView(
          value: ref.watch(inboxProvider),
          onRetry: () => ref.invalidate(inboxProvider),
          data: (all) {
            final items = [for (final e in all) if (filter == null || e.status == filter) e];
            return items.isEmpty
              ? EmptyState(
                  icon: Icons.chat_bubble_outline,
                  title: filter == null ? 'No enquiries yet' : 'No enquiries with this status',
                  message: isBusiness
                      ? 'Enquiries from customers appear here once your listing is verified.'
                      : 'Open a business and send an enquiry to start a conversation.',
                )
              : Column(
                  children: [
                    for (final e in items)
                      Card(
                        child: ListTile(
                          title: Text(e.subject),
                          subtitle: Text('${isBusiness ? e.customerName : e.businessName} · ${dateTime(e.updatedAt)}'),
                          trailing: StatusBadge(e.status),
                          onTap: () => context.go('/enquiries/${e.id}'),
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
