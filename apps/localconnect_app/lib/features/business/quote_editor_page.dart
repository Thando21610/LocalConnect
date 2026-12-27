import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_client.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../enquiries/providers.dart';

class _Line {
  _Line([String description = '', String quantity = '1', String price = ''])
      : description = TextEditingController(text: description),
        quantity = TextEditingController(text: quantity),
        price = TextEditingController(text: price);

  final TextEditingController description;
  final TextEditingController quantity;
  final TextEditingController price;

  static double? parse(TextEditingController c) => double.tryParse(c.text.trim().replaceAll(',', '.'));

  double get total => (parse(quantity) ?? 0) * (parse(price) ?? 0);

  void dispose() {
    description.dispose();
    quantity.dispose();
    price.dispose();
  }
}

/// Creates a quotation for an enquiry, or edits an unsent draft.
class QuoteEditorPage extends ConsumerStatefulWidget {
  const QuoteEditorPage({super.key, required this.enquiryId, this.quoteId});

  final String enquiryId;
  final String? quoteId;

  @override
  ConsumerState<QuoteEditorPage> createState() => _QuoteEditorPageState();
}

class _QuoteEditorPageState extends ConsumerState<QuoteEditorPage> {
  final _form = GlobalKey<FormState>();
  final _notes = TextEditingController();
  final _lines = <_Line>[_Line()];
  DateTime _validUntil = DateTime.now().add(const Duration(days: 14));
  bool _loading = false;

  @override
  void initState() {
    super.initState();
    if (widget.quoteId != null) { _load(); }
  }

  Future<void> _load() async {
    setState(() => _loading = true);
    try {
      final quote = await ref.read(apiClientProvider).one('/quotes/${widget.quoteId}', Quote.fromJson);
      if (!mounted) return;
      for (final line in _lines) {
        line.dispose();
      }
      _lines
        ..clear()
        ..addAll([for (final l in quote.lines) _Line(l.description, '${l.quantity}', l.unitPrice.toStringAsFixed(2))]);
      _notes.text = quote.notes ?? '';
      _validUntil = quote.validUntil;
    } on ApiException catch (error) {
      if (mounted) showMessage(context, '$error');
    }
    if (mounted) setState(() => _loading = false);
  }

  @override
  void dispose() {
    _notes.dispose();
    for (final line in _lines) {
      line.dispose();
    }
    super.dispose();
  }

  Future<void> _save(bool send) async {
    if (!_form.currentState!.validate()) return;
    final end = DateTime(_validUntil.year, _validUntil.month, _validUntil.day, 23, 59);
    final body = {
      'enquiryId': widget.enquiryId,
      'validUntil': end.toUtc().toIso8601String(),
      'notes': _notes.text,
      'send': send,
      'lines': [
        for (final l in _lines)
          {'description': l.description.text, 'quantity': _Line.parse(l.quantity), 'unitPrice': _Line.parse(l.price)},
      ],
    };
    final ok = await attempt(context, () async {
      final api = ref.read(apiClientProvider);
      await (widget.quoteId == null ? api.post('/business/quotes', body) : api.put('/business/quotes/${widget.quoteId}', body));
    }, success: send ? 'Quotation sent' : 'Draft saved');
    if (ok && mounted) {
      ref.invalidate(quotesProvider);
      ref.invalidate(inboxProvider);
      ref.invalidate(threadProvider(widget.enquiryId));
      context.go('/enquiries/${widget.enquiryId}');
    }
  }

  String? _number(String? value, {bool positive = false}) {
    final n = double.tryParse((value ?? '').trim().replaceAll(',', '.'));
    return n == null || n < 0 || (positive && n == 0) ? 'Enter a number' : null;
  }

  @override
  Widget build(BuildContext context) {
    final total = _lines.fold<double>(0, (sum, l) => sum + l.total);
    return PageBody(
      title: widget.quoteId == null ? 'New quotation' : 'Edit quotation',
      actions: [TextButton(onPressed: () => context.go('/enquiries/${widget.enquiryId}'), child: const Text('Cancel'))],
      children: [
        if (_loading)
          const Center(child: CircularProgressIndicator())
        else
          Form(
            key: _form,
            onChanged: () => setState(() {}),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                for (var i = 0; i < _lines.length; i++)
                  Card(
                    key: ObjectKey(_lines[i]),
                    child: Padding(
                      padding: const EdgeInsets.all(12),
                      child: Column(
                        children: [
                          TextFormField(
                            controller: _lines[i].description,
                            decoration: InputDecoration(labelText: 'Line ${i + 1} description'),
                            validator: (v) => (v ?? '').trim().isEmpty ? 'Describe this line' : null,
                          ),
                          const SizedBox(height: 8),
                          Row(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Expanded(
                                child: TextFormField(
                                  controller: _lines[i].quantity,
                                  keyboardType: TextInputType.number,
                                  decoration: const InputDecoration(labelText: 'Quantity'),
                                  validator: (v) => _number(v, positive: true),
                                ),
                              ),
                              const SizedBox(width: 8),
                              Expanded(
                                child: TextFormField(
                                  controller: _lines[i].price,
                                  keyboardType: TextInputType.number,
                                  decoration: const InputDecoration(labelText: 'Unit price (R)'),
                                  validator: _number,
                                ),
                              ),
                              IconButton(
                                tooltip: 'Remove line ${i + 1}',
                                onPressed: _lines.length == 1
                                    ? null
                                    : () => setState(() {
                                          final removed = _lines.removeAt(i);
                                          WidgetsBinding.instance.addPostFrameCallback((_) => removed.dispose());
                                        }),
                                icon: const Icon(Icons.delete_outline),
                              ),
                            ],
                          ),
                        ],
                      ),
                    ),
                  ),
                Align(
                  alignment: Alignment.centerLeft,
                  child: TextButton.icon(
                    onPressed: _lines.length >= 50 ? null : () => setState(() => _lines.add(_Line())),
                    icon: const Icon(Icons.add),
                    label: const Text('Add line'),
                  ),
                ),
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text('Valid until ${date(_validUntil)}'),
                  trailing: OutlinedButton(
                    onPressed: () async {
                      final now = DateTime.now();
                      final picked = await showDatePicker(
                        context: context,
                        firstDate: now,
                        lastDate: now.add(const Duration(days: 360)),
                        initialDate: _validUntil.isBefore(now) ? now : _validUntil,
                      );
                      if (picked != null && mounted) { setState(() => _validUntil = picked); }
                    },
                    child: const Text('Change date'),
                  ),
                ),
                TextFormField(controller: _notes, minLines: 2, maxLines: 4, decoration: const InputDecoration(labelText: 'Notes (optional)')),
                const SizedBox(height: 16),
                Text('Total ${money(total)}', textAlign: TextAlign.right, style: Theme.of(context).textTheme.titleLarge),
                const SizedBox(height: 16),
                Wrap(
                  alignment: WrapAlignment.end,
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    BusyButton(label: 'Save draft', tonal: true, onPressed: () => _save(false)),
                    BusyButton(label: 'Send to customer', icon: Icons.send, onPressed: () => _save(true)),
                  ],
                ),
              ],
            ),
          ),
      ],
    );
  }
}
