using UnityEngine.Events;
using TigerForge;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using System;

public class ShopItemBase : MonoBehaviour
{
    public TypePackIAP typePack;
    [SerializeField] protected Button buyBtn;
    [SerializeField] protected Text priceTxt;

    protected UnityAction actionIAPInited;
    protected SalePackDataModel pack;

    public virtual void Init()
    {
        buyBtn.onClick.AddListener(Buy);

        priceTxt.text = IAPManager.GetPrice(typePack);
        pack = GameController.Instance.dataContain.salePackDatabase.GetPack(typePack);

        actionIAPInited = () => { priceTxt.text = IAPManager.GetPrice(typePack); };
        EventManager.StartListening(EventName.IAP_INIT_DONE, actionIAPInited);
    }    

    public virtual void Buy()
    {
        IAPManager.BuyProduct(typePack, buyBtn.gameObject);
    }    

    protected virtual void OnDestroy()
    {
        EventManager.StopListening(EventName.IAP_INIT_DONE, actionIAPInited);
    }    
}
