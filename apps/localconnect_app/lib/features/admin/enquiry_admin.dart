import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import 'providers.dart';
import 'widgets.dart';

const _statuses = [('New', 'New'), ('InProgress', 'In progress'), ('Quoted', 'Quoted'), ('Closed', 'Closed')];

class EnquiriesSection extends ConsumerStatefulWidget {
  const EnquiriesSection({super.key});

  @override
  ConsumerState<EnquiriesSection> createState() => _EnquiriesSectionState();
}

class _EnquiriesSectionState extends ConsumerState<EnquiriesSection> {
  EnquiryFilter _filter = (status: null, q: '', page: 1);
  String? _selected;
  final _reply = TextEditingController();

  @override
  void dispose() {
    _reply.dispose();
    super.dispose();
  }

  Future<void> _send(String id) async {
    final body = _reply.text.trim();
    if (body.isEmpty) {
      showMessage(context, 'Write a response first.');
      return;
    }
    await attempt(context, () async {
      await ref.read(apiClientProvider).post('/admin/enquiries/$id/messages', {'body': body});
      _reply.clear();
      reloadAdmin(ref);
    }, success: 'Response sent');
  }

  Widget _conversation(String id) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      Align(
        alignment: Alignment.centerLeft,
        child: TextButton.icon(
          onPressed: () => setState(() => _selected = null),
          icon: const Icon(Icons.arrow_back),
          label: const Text('All enquiries'),
        ),
      ),
      AsyncView(
        value: ref.watch(adminEnquiryProvider(id)),
        onRetry: () => ref.invalidate(adminEnquiryProvider(id)),
        data: (detail) => Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Record(
              detail.enquiry.subject,
              '${detail.enquiry.customerName} · ${detail.enquiry.businessName}${detail.itemName == null ? '' : ' · ${detail.itemName}'}',
              status: detail.enquiry.status,
            ),
            Choices<String>(
              _statuses,
              selected: detail.enquiry.status,
              onSelected: (status) => attempt(context, () async {
                await ref.read(apiClientProvider).put('/admin/enquiries/$id/status', {'status': status});
                reloadAdmin(ref);
              }, success: 'Status updated'),
            ),
            for (final message in detail.messages)
              Card(
                child: ListTile(
                  leading: const Icon(Icons.chat_bubble_outline),
                  title: Text('${message.senderName} · ${dateTime(message.createdAt)}'),
                  subtitle: Text(message.body),
                ),
              ),
            if (detail.quotes.isNotEmpty) ...[
              const SizedBox(height: 8),
              const Text('Quotations', style: TextStyle(fontWeight: FontWeight.w700)),
              for (final quote in detail.quotes)
                ListTile(
                  title: Text('${quote.status} · ${money(quote.total)}'),
                  subtitle: Text(quote.lines.map((line) => line.description).join(', ')),
                ),
            ],
            const SizedBox(height: 12),
            TextField(
              controller: _reply,
              minLines: 2,
              maxLines: 5,
              maxLength: 4000,
              decoration: const InputDecoration(
                labelText: 'Administrator response',
                hintText: 'Write a response to the customer and business...',
                border: OutlineInputBorder(),
              ),
            ),
            Align(
              alignment: Alignment.centerRight,
              child: BusyButton(label: 'Send response', onPressed: () => _send(id)),
            ),
          ],
        ),
      ),
    ],
  );

  @override
  Widget build(BuildContext context) {
    if (_selected != null) return _conversation(_selected!);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        SearchField(
          'Search subject, business or customer, then press Enter',
          initial: _filter.q,
          onSearch: (q) => setState(() => _filter = (status: _filter.status, q: q, page: 1)),
        ),
        Choices<String?>(
          const [(null, 'All'), ..._statuses],
          selected: _filter.status,
          onSelected: (status) => setState(() => _filter = (status: status, q: _filter.q, page: 1)),
        ),
        AsyncView(
          value: ref.watch(adminEnquiriesProvider(_filter)),
          onRetry: () => reloadAdmin(ref),
          data: (page) => Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (page.items.isEmpty) const EmptyState(icon: Icons.inbox_outlined, title: 'No enquiries'),
              for (final enquiry in page.items)
                Record(
                  enquiry.subject,
                  '${enquiry.customerName} · ${enquiry.businessName} · ${dateTime(enquiry.updatedAt)}',
                  status: enquiry.status,
                  actions: [
                    OutlinedButton.icon(
                      onPressed: () => setState(() {
                        _selected = enquiry.id;
                        _reply.clear();
                      }),
                      icon: const Icon(Icons.forum_outlined),
                      label: const Text('Open conversation'),
                    ),
                  ],
                ),
              Pager(
                page: page.page,
                hasMore: page.hasMore,
                onPage: (p) => setState(() => _filter = (status: _filter.status, q: _filter.q, page: p)),
              ),
            ],
          ),
        ),
      ],
    );
  }
}
